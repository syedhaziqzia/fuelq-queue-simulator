using System;

namespace FuelQ.Models;

/// <summary>
/// M/M/s/K Multi-server Markovian queuing model with finite system capacity K (K ≥ s).
/// Always reaches steady state for any λ > 0, μ > 0, 1 ≤ s ≤ K.
/// </summary>
public static class MMsKCalculator
{
    public static (QueueMetrics? Metrics, string? Error) Calculate(double lambda, double mu, int s, int capacityK)
    {
        if (lambda <= 0 || mu <= 0)
            return (null, "Both λ and μ must be positive numbers.");
        if (s < 1)
            return (null, "Number of servers s must be ≥ 1.");
        if (s > 50)
            return (null, "s > 50 is not supported by this calculator (enter 50 pumps or fewer).");
        if (capacityK < s)
            return (null, $"System capacity K ({capacityK}) must be ≥ number of servers s ({s}).");
        if (capacityK > 500)
            return (null, "System capacity K > 500 is not supported by this calculator.");

        double a = lambda / mu;
        double rhoRaw = a / s;

        // Compute log-weights to avoid any overflow for large a or K
        var logC = new double[capacityK + 1];
        logC[0] = 0.0;
        double maxLog = 0.0;
        for (int n = 1; n <= capacityK; n++)
        {
            double ratio = n <= s ? a / n : rhoRaw;
            logC[n] = logC[n - 1] + Math.Log(ratio);
            if (logC[n] > maxLog) maxLog = logC[n];
        }

        var probs = new double[capacityK + 1];
        double sum = 0.0;
        for (int n = 0; n <= capacityK; n++)
        {
            probs[n] = Math.Exp(logC[n] - maxLog);
            sum += probs[n];
        }
        for (int n = 0; n <= capacityK; n++)
            probs[n] /= sum;

        double p0 = probs[0];
        double pk = probs[capacityK];
        double lambdaEff = lambda * (1.0 - pk);

        double l = 0.0, lq = 0.0, pw = 0.0;
        for (int n = 0; n <= capacityK; n++)
        {
            l += n * probs[n];
            if (n >= s)
            {
                lq += (n - s) * probs[n];
                pw += probs[n];
            }
        }

        double w  = lambdaEff > 0 ? l / lambdaEff : 0.0;
        double wq = lambdaEff > 0 ? lq / lambdaEff : 0.0;
        double rhoEff = Math.Clamp(lambdaEff / (s * mu), 0.0, 1.0);

        string formula = "P_n = (aⁿ/n!)P₀ (n<s), (aˢ/s!)·(a/s)ⁿ⁻ˢ·P₀ (s≤n≤K) · P_K = blocking prob · λ_eff = λ(1−P_K) · L = Σ n·P_n · Lq = Σ(n−s)P_n · Wq = Lq/λ_eff";

        var metrics = new QueueMetrics(
            Lambda: lambda,
            Mu: mu,
            S: s,
            Rho: rhoEff,
            TrafficIntensity: a,
            Lq: lq,
            L: l,
            Wq: wq,
            W: w,
            P0: p0,
            Pwait: pw,
            Ca: 1.0,
            Cs: 1.0,
            ModelName: $"M/M/{s}/{capacityK}",
            FormulaUsed: formula,
            HasExactStateProbabilities: true,
            CapacityK: capacityK,
            BlockingProbability: pk,
            EffectiveLambda: lambdaEff
        );

        return (metrics, null);
    }
}
