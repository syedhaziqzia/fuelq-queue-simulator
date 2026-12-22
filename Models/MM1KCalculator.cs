using System;

namespace FuelQ.Models;

/// <summary>
/// M/M/1/K Single-server Markovian queuing model with finite system capacity K.
/// Always reaches steady state for any λ > 0, μ > 0, K ≥ 1 (even when λ/μ ≥ 1).
/// </summary>
public static class MM1KCalculator
{
    public static (QueueMetrics? Metrics, string? Error) Calculate(double lambda, double mu, int capacityK)
    {
        if (lambda <= 0 || mu <= 0)
            return (null, "Both λ and μ must be positive numbers.");
        if (capacityK < 1)
            return (null, "System capacity K must be ≥ 1.");
        if (capacityK > 500)
            return (null, "System capacity K > 500 is not supported by this calculator.");

        double a = lambda / mu; // Offered traffic intensity ρ_0 = λ/μ
        double p0, pk, l;

        if (Math.Abs(a - 1.0) < 1e-12)
        {
            p0 = 1.0 / (capacityK + 1);
            pk = p0;
            l  = capacityK / 2.0;
        }
        else
        {
            // Compute iteratively or via powers while avoiding overflow when a > 1
            if (a < 1.0)
            {
                double aK1 = Math.Pow(a, capacityK + 1);
                p0 = (1.0 - a) / (1.0 - aK1);
                pk = p0 * Math.Pow(a, capacityK);
                l  = a / (1.0 - a) - (capacityK + 1) * aK1 / (1.0 - aK1);
            }
            else
            {
                // Rewrite in terms of r = 1/a < 1 so large K never overflows
                double r = 1.0 / a;
                double rK1 = Math.Pow(r, capacityK + 1);
                pk = (1.0 - r) / (1.0 - rK1);
                p0 = pk * Math.Pow(r, capacityK);
                // L = Σ_{n=0}^K n · P_n = K - Σ_{m=0}^K m · P_{K-m}
                double revL = r / (1.0 - r) - (capacityK + 1) * rK1 / (1.0 - rK1);
                l = capacityK - revL;
            }
        }

        double lambdaEff = lambda * (1.0 - pk);
        double rhoEff = Math.Clamp(1.0 - p0, 0.0, 1.0); // = λ_eff / μ
        double lq = Math.Max(0.0, l - rhoEff);
        double w  = lambdaEff > 0 ? l / lambdaEff : 0.0;
        double wq = lambdaEff > 0 ? lq / lambdaEff : 0.0;
        double pw = rhoEff; // Probability server is busy

        string formula = "P₀ = (1−a)/(1−aᴷ⁺¹), P_K = P₀·aᴷ, λ_eff = λ(1−P_K), L = a/(1−a) − (K+1)aᴷ⁺¹/(1−aᴷ⁺¹), Lq = L − (1−P₀), W = L/λ_eff, Wq = Lq/λ_eff";

        var metrics = new QueueMetrics(
            Lambda: lambda,
            Mu: mu,
            S: 1,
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
            ModelName: $"M/M/1/{capacityK}",
            FormulaUsed: formula,
            HasExactStateProbabilities: true,
            CapacityK: capacityK,
            BlockingProbability: pk,
            EffectiveLambda: lambdaEff
        );

        return (metrics, null);
    }
}
