using System;

namespace FuelQ.Models;

/// <summary>
/// M/M/∞ Infinite-server Markovian queuing model (self-service / ample servers).
/// Always stable for any λ > 0, μ > 0: no waiting (Lq = 0, Wq = 0), state distribution is Poisson(λ/μ).
/// </summary>
public static class MMInfCalculator
{
    public static (QueueMetrics? Metrics, string? Error) Calculate(double lambda, double mu)
    {
        if (lambda <= 0 || mu <= 0)
            return (null, "Both λ and μ must be positive numbers.");

        double a  = lambda / mu;     // Mean number of busy servers = L
        double p0 = Math.Exp(-a);    // P(0 customers in system)
        double w  = 1.0 / mu;        // No waiting: W = 1/μ

        const string formula = "Lq = 0, Wq = 0, L = a = λ/μ, W = 1/μ, P₀ = e^(−a), P(n) = e^(−a)·aⁿ/n! (Poisson)";

        var metrics = new QueueMetrics(
            Lambda: lambda,
            Mu: mu,
            S: int.MaxValue,
            Rho: 0.0,
            TrafficIntensity: a,
            Lq: 0.0,
            L: a,
            Wq: 0.0,
            W: w,
            P0: p0,
            Pwait: 0.0,
            Ca: 1.0,
            Cs: 1.0,
            ModelName: "M/M/∞",
            FormulaUsed: formula,
            HasExactStateProbabilities: true,
            IsInfiniteServer: true
        );

        return (metrics, null);
    }
}
