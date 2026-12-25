using System;
using System.Collections.Generic;
using System.Linq;

namespace FuelQ.Simulation;

/// <summary>One independent replication (one random-number stream) of the DES model.</summary>
public record ReplicationRow(
    int Replication,
    int Seed,
    int Arrivals,      // vehicles that arrived in [0, T] (served + balked) — a random variable N(T)
    int Served,
    int Balked,
    double AvgWq,
    double AvgLq,
    double Utilization);

/// <summary>Across-replication statistics for one output measure.</summary>
public record ReplicationStatRow(
    string Measure,
    string Symbol,
    double Mean,
    double StdDev,
    double Min,
    double Max,
    double CiHalfWidth,   // 95% confidence half-width (Student t, R − 1 df)
    string Expected);     // theoretical value where one exists

public record ReplicationSummary(
    DESSimulationResult FirstRun,          // full detail (tables, charts) of replication 1
    List<ReplicationRow> Rows,
    List<ReplicationStatRow> Stats,
    bool IsTimeBased,                      // true when the run length T (not a fixed N) ended every replication
    double ExpectedArrivals,               // E[N(T)] ≈ T / E[interarrival]  (= λT)
    double ExpectedArrivalsStdDev);        // √Var[N(T)] ≈ √(T·σ²/μ³)  (= √(λT) for Poisson arrivals)

/// <summary>
/// Runs R independent replications of the same DES configuration, each with its own seed
/// (base seed + replication index), so the number of customers and every KPI are reported
/// as random outputs with a mean, spread and 95% confidence interval.
/// </summary>
public static class DESReplicationRunner
{
    public const int MaxReplications = 100;

    public static ReplicationSummary Run(DESSimConfig cfg, int replications)
    {
        int reps = Math.Clamp(replications, 1, MaxReplications);
        int limit = GeneralDESimulator.ResolveCustomerLimit(cfg.CustomerLimit);

        DESSimulationResult? first = null;
        var rows = new List<ReplicationRow>(reps);
        bool everyRunTimeBased = true;

        for (int i = 0; i < reps; i++)
        {
            int seed = unchecked(cfg.RandomSeed + i);
            var res = GeneralDESimulator.Run(cfg with { RandomSeed = seed });
            first ??= res;

            int arrivals = res.TotalCustomersServed + res.BalkedCount;
            if (arrivals >= limit) everyRunTimeBased = false;

            rows.Add(new ReplicationRow(
                Replication: i + 1,
                Seed: seed,
                Arrivals: arrivals,
                Served: res.TotalCustomersServed,
                Balked: res.BalkedCount,
                AvgWq: res.AvgWaitingTime,
                AvgLq: res.AvgQueueLength,
                Utilization: res.ServerUtilization));
        }

        // Renewal-process count N(T): E ≈ T/μ, Var ≈ T·σ²/μ³ (exact λT and λT for Poisson)
        var (iatMean, iatVar) = GeneralDESimulator.Moments(cfg.ArrivalDist);
        bool hasT = cfg.DurationLimit > 0 && cfg.DurationLimit < double.MaxValue && iatMean > 0;
        double expN = hasT ? cfg.DurationLimit / iatMean : double.NaN;
        double expSd = hasT ? Math.Sqrt(cfg.DurationLimit * iatVar / Math.Pow(iatMean, 3)) : double.NaN;

        string u = first!.TimeUnitStr;
        string expArrivals = everyRunTimeBased && hasT
            ? $"λT = {expN:F1}  (σ ≈ {expSd:F1})"
            : "— (fixed N)";

        var stats = new List<ReplicationStatRow>
        {
            Stat("Vehicles arriving in T", "N(T)", rows.Select(r => (double)r.Arrivals), expArrivals),
            Stat("Vehicles served", "Served", rows.Select(r => (double)r.Served), "—"),
            Stat($"Avg waiting time ({u})", "Wq", rows.Select(r => r.AvgWq), "see comparison table"),
            Stat("Avg queue length", "Lq", rows.Select(r => r.AvgLq), "see comparison table"),
            Stat("Server utilization", "ρ", rows.Select(r => r.Utilization), "see comparison table"),
        };
        if (rows.Any(r => r.Balked > 0))
            stats.Insert(2, Stat("Vehicles balked / blocked", "Balked", rows.Select(r => (double)r.Balked), "—"));

        return new ReplicationSummary(first, rows, stats, everyRunTimeBased, expN, expSd);
    }

    private static ReplicationStatRow Stat(string measure, string symbol, IEnumerable<double> values, string expected)
    {
        double[] x = values.ToArray();
        int n = x.Length;
        double mean = x.Average();
        double sd = n > 1 ? Math.Sqrt(x.Sum(v => (v - mean) * (v - mean)) / (n - 1)) : 0.0;
        double half = n > 1 ? StudentT975(n - 1) * sd / Math.Sqrt(n) : 0.0;
        return new ReplicationStatRow(measure, symbol, mean, sd, x.Min(), x.Max(), half, expected);
    }

    /// <summary>Two-sided 95% Student-t critical value t(0.975, df).</summary>
    public static double StudentT975(int df)
    {
        double[] table =
        [
            12.706, 4.303, 3.182, 2.776, 2.571, 2.447, 2.365, 2.306, 2.262, 2.228,
            2.201, 2.179, 2.160, 2.145, 2.131, 2.120, 2.110, 2.101, 2.093, 2.086,
            2.080, 2.074, 2.069, 2.064, 2.060, 2.056, 2.052, 2.048, 2.045, 2.042
        ];
        if (df < 1) return double.NaN;
        if (df <= table.Length) return table[df - 1];
        if (df <= 40) return 2.021;
        if (df <= 60) return 2.000;
        if (df <= 120) return 1.980;
        return 1.960;
    }
}
