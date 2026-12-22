using System;
using System.Collections.Generic;
using System.Linq;
using FuelQ.Distributions;

namespace FuelQ.Statistics;

/// <summary>
/// Pearson Chi-Square Goodness-of-Fit test for Inter-Arrival Times or Service Durations
/// against Exponential, Normal, Uniform, or Gamma candidate distributions.
/// </summary>
public static class ChiSquareGoodnessOfFit
{
    public enum TargetMetric { InterArrivalTime, ServiceDuration }
    public enum CandidateDistribution { Exponential, Normal, Uniform, Gamma }

    public record Result(
        int    Bins,
        int    DegreesOfFreedom,
        double ChiSquareStat,
        double CriticalValue,
        double PValue,
        bool   H0Accepted,
        double EstimatedLambda,
        double[] Observed,
        double[] Expected,
        double[] BinEdges,
        string TargetLabel = "Inter-arrival times",
        string DistributionLabel = "Exponential",
        string ParameterSummary = "",
        int    EstimatedParams = 1);

    /// <param name="records">
    /// Records to test. All inter-arrival times are used, including any flagged as
    /// service-time outliers: trimming the long right tail of exponential data would
    /// bias λ̂ upwards and make the test reject true exponential data too often.
    /// </param>
    /// <param name="k">Number of equal-probability bins (default 10, df = k − 2).</param>
    /// <param name="alpha">Significance level (default 0.05).</param>
    public static Result Run(
        IList<ForecourtObservationRecord> records,
        int k = 10, double alpha = 0.05) =>
        Run(records, TargetMetric.InterArrivalTime, CandidateDistribution.Exponential, k, alpha);

    /// <summary>
    /// Runs a Pearson Chi-Square Goodness-of-Fit test on either Inter-Arrival Times
    /// or Service Durations against the chosen candidate distribution.
    /// </summary>
    public static Result Run(
        IList<ForecourtObservationRecord> records,
        TargetMetric target,
        CandidateDistribution dist = CandidateDistribution.Exponential,
        int k = 10,
        double alpha = 0.05)
    {
        int n = records.Count;
        if (n == 0)
            throw new ArgumentException("At least one record is required.", nameof(records));

        int p = dist == CandidateDistribution.Exponential ? 1 : 2;
        if (k - 1 - p < 1)
            throw new ArgumentOutOfRangeException(nameof(k), $"Need at least {p + 2} bins (df = k − 1 − {p} must be ≥ 1).");

        double[] values = target == TargetMetric.ServiceDuration
            ? [.. records.Select(r => r.ServiceDuration).OrderBy(x => x)]
            : [.. records.Select(r => r.InterArrivalTime).OrderBy(x => x)];

        string targetLabel = target == TargetMetric.ServiceDuration
            ? "Service durations"
            : "Inter-arrival times";

        double mean = values.Average();
        double variance = n > 1
            ? values.Sum(x => (x - mean) * (x - mean)) / (n - 1)
            : 0.0;
        double stdDev = Math.Sqrt(Math.Max(variance, 1e-12));
        double rate = mean > 0 ? 1.0 / mean : 1.0;

        // Equal-probability bins: each bin has expected count n / k
        var edges = new double[k + 1];
        string distLabel;
        string paramSummary;

        switch (dist)
        {
            case CandidateDistribution.Normal:
            {
                distLabel = "Normal";
                paramSummary = $"μ = {mean:F2} s, σ = {stdDev:F2} s";
                edges[0] = double.NegativeInfinity;
                for (int i = 1; i < k; i++)
                    edges[i] = mean + stdDev * NormalDistribution.InverseStandardCdf((double)i / k);
                edges[k] = double.PositiveInfinity;
                break;
            }
            case CandidateDistribution.Uniform:
            {
                double min = values[0];
                double max = values[^1] > min ? values[^1] : min + 1.0;
                distLabel = "Uniform";
                paramSummary = $"[{min:F1}, {max:F1}] s";
                edges[0] = double.NegativeInfinity;
                for (int i = 1; i < k; i++)
                    edges[i] = min + (max - min) * ((double)i / k);
                edges[k] = double.PositiveInfinity;
                break;
            }
            case CandidateDistribution.Gamma:
            {
                double safeMean = mean > 0 ? mean : 1.0;
                double safeVar  = variance > 1e-12 ? variance : safeMean * safeMean;
                double shape    = (safeMean * safeMean) / safeVar;
                double scale    = safeVar / safeMean;
                var gammaDist   = new GammaDistribution(shape, scale);
                distLabel = "Gamma (Erlang)";
                paramSummary = $"k = {shape:F2}, θ = {scale:F2} s";
                edges[0] = 0;
                for (int i = 1; i < k; i++)
                    edges[i] = gammaDist.Quantile((double)i / k);
                edges[k] = double.PositiveInfinity;
                break;
            }
            default: // Exponential
            {
                distLabel = "Exponential";
                string rateSym = target == TargetMetric.ServiceDuration ? "μ" : "λ";
                paramSummary = $"{rateSym} = {rate:F4} veh/s";
                edges[0] = 0;
                for (int i = 1; i < k; i++)
                    edges[i] = -Math.Log(1.0 - (double)i / k) / rate;
                edges[k] = double.PositiveInfinity;
                break;
            }
        }

        var observed = new double[k];
        foreach (double t in values)
        {
            for (int b = 0; b < k; b++)
            {
                if (t >= edges[b] && (t < edges[b + 1] || double.IsPositiveInfinity(edges[b + 1])))
                {
                    observed[b]++;
                    break;
                }
            }
        }

        double expected  = (double)n / k;
        double chiSqStat = 0;
        for (int b = 0; b < k; b++)
            chiSqStat += Math.Pow(observed[b] - expected, 2) / expected;

        int df          = k - 1 - p;
        double critical = ChiSquareCritical(df, alpha);
        double pValue   = 1.0 - ChiSquareCDF(chiSqStat, df);
        bool   h0       = chiSqStat < critical;

        var expectedArr = new double[k];
        for (int b = 0; b < k; b++) expectedArr[b] = expected;

        return new Result(k, df, chiSqStat, critical, pValue, h0, rate, observed, expectedArr, edges,
            targetLabel, distLabel, paramSummary, p);
    }

    /// <summary>Exact chi-square CDF: F(x; df) = P(df/2, x/2), the regularized lower incomplete gamma.</summary>
    public static double ChiSquareCDF(double x, int df)
    {
        if (df < 1) throw new ArgumentOutOfRangeException(nameof(df), "df must be ≥ 1.");
        if (x <= 0) return 0;
        return GammaDistribution.LowerIncompleteGammaRatio(df / 2.0, x / 2.0);
    }

    // chi-square critical value via binary search on the exact CDF
    public static double ChiSquareCritical(int df, double alpha)
    {
        double lo = 0, hi = 200;
        for (int i = 0; i < 60; i++)
        {
            double mid = (lo + hi) / 2;
            if (ChiSquareCDF(mid, df) < 1 - alpha)
                lo = mid;
            else
                hi = mid;
        }
        return Math.Round((lo + hi) / 2, 3);
    }
}
