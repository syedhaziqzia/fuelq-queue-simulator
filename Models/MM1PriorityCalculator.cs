using System;
using System.Collections.Generic;
using System.Linq;

namespace FuelQ.Models;

public record PriorityClassInput(int Priority, string Name, double Lambda, double Mu);

public record PriorityClassMetrics(
    int Priority,
    string Name,
    double Lambda,
    double Mu,
    double SharePct,
    double RhoK,
    double Wq,
    double W,
    double Lq,
    double L
);

public record PriorityQueueMetrics(
    QueueMetrics Overall,
    List<PriorityClassMetrics> Classes,
    double MeanResidualServiceW0
);

/// <summary>
/// Non-preemptive (head-of-line) M/M/1 priority queuing calculator using Cobham's formula.
/// Priority 1 is the highest priority class; within each class service is FCFS.
/// </summary>
public static class MM1PriorityCalculator
{
    /// <summary>
    /// Calculates non-preemptive M/M/1 priority metrics when all classes share a common service rate μ
    /// and arrive with given probability shares summing to 1.
    /// </summary>
    public static (PriorityQueueMetrics? Metrics, string? Error) Calculate(
        double totalLambda,
        double mu,
        IReadOnlyList<(int Priority, string Name, double Share)> classes)
    {
        if (totalLambda <= 0 || mu <= 0)
            return (null, "Both λ and μ must be positive numbers.");
        if (classes == null || classes.Count == 0)
            return (null, "At least one priority class is required.");

        double sumShare = classes.Sum(c => c.Share);
        if (sumShare <= 0)
            return (null, "Priority class shares must sum to a positive value.");

        var inputs = classes
            .OrderBy(c => c.Priority)
            .Select(c => new PriorityClassInput(c.Priority, c.Name, totalLambda * (c.Share / sumShare), mu))
            .ToList();

        return Calculate(inputs);
    }

    /// <summary>
    /// General Cobham non-preemptive M/M/1 priority formula with per-class λ_k and μ_k.
    /// </summary>
    public static (PriorityQueueMetrics? Metrics, string? Error) Calculate(
        IReadOnlyList<PriorityClassInput> classes)
    {
        if (classes == null || classes.Count == 0)
            return (null, "At least one priority class is required.");

        var ordered = classes.OrderBy(c => c.Priority).ToList();
        foreach (var c in ordered)
        {
            if (c.Lambda < 0)
                return (null, $"Arrival rate for class {c.Priority} ({c.Name}) cannot be negative.");
            if (c.Mu <= 0)
                return (null, $"Service rate μ for class {c.Priority} ({c.Name}) must be positive.");
        }

        double totalLambda = ordered.Sum(c => c.Lambda);
        if (totalLambda <= 0)
            return (null, "Total arrival rate λ must be positive.");

        double totalRho = ordered.Sum(c => c.Lambda / c.Mu);
        if (totalRho >= 1.0)
            return (null, $"System is UNSTABLE: total utilization ρ = {totalRho:F4} ≥ 1.0.");

        // Mean residual service time of the customer currently in service:
        // For exponential service, E[S_j^2] = 2 / μ_j^2, so W0 = Σ (λ_j · E[S_j^2] / 2) = Σ (λ_j / μ_j^2)
        double w0 = ordered.Sum(c => c.Lambda / (c.Mu * c.Mu));

        var classResults = new List<PriorityClassMetrics>(ordered.Count);
        double sigmaPrev = 0.0;
        double weightedWq = 0.0;
        double weightedW = 0.0;
        double totalLq = 0.0;
        double totalL = 0.0;

        foreach (var c in ordered)
        {
            double rhoK = c.Lambda / c.Mu;
            double sigmaCurr = sigmaPrev + rhoK;

            // Cobham's formula: Wq_k = W0 / [(1 - σ_{k-1})(1 - σ_k)]
            double wqK = w0 / ((1.0 - sigmaPrev) * (1.0 - sigmaCurr));
            double wK  = wqK + (1.0 / c.Mu);
            double lqK = c.Lambda * wqK;
            double lK  = c.Lambda * wK;

            classResults.Add(new PriorityClassMetrics(
                Priority: c.Priority,
                Name: c.Name,
                Lambda: c.Lambda,
                Mu: c.Mu,
                SharePct: (c.Lambda / totalLambda) * 100.0,
                RhoK: rhoK,
                Wq: wqK,
                W: wK,
                Lq: lqK,
                L: lK
            ));

            weightedWq += c.Lambda * wqK;
            weightedW  += c.Lambda * wK;
            totalLq    += lqK;
            totalL     += lK;
            sigmaPrev   = sigmaCurr;
        }

        double overallWq = weightedWq / totalLambda;
        double overallW  = weightedW  / totalLambda;
        double effMu     = totalLambda / totalRho; // Harmonically weighted effective μ
        double p0        = 1.0 - totalRho;

        const string formula = "Cobham (Non-Preemptive M/M/1): W₀ = Σ(λⱼ/μⱼ²), σₖ = Σⱼ≤ₖ ρⱼ, Wqₖ = W₀ / [(1−σₖ₋₁)(1−σₖ)], Wₖ = Wqₖ + 1/μₖ";

        var overall = new QueueMetrics(
            Lambda: totalLambda,
            Mu: effMu,
            S: 1,
            Rho: totalRho,
            TrafficIntensity: totalRho,
            Lq: totalLq,
            L: totalL,
            Wq: overallWq,
            W: overallW,
            P0: p0,
            Pwait: totalRho,
            Ca: 1.0,
            Cs: 1.0,
            ModelName: "M/M/1 (Priority NP)",
            FormulaUsed: formula,
            HasExactStateProbabilities: false
        );

        return (new PriorityQueueMetrics(overall, classResults, w0), null);
    }
}
