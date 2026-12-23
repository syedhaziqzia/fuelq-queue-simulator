using System;

namespace FuelQ.Models;

/// <summary>
/// Unified immutable metrics record matching the PSO / Shell Maskan simulator outputs.
/// </summary>
public record QueueMetrics(
    double Lambda,
    double Mu,
    int S,
    double Rho,
    double TrafficIntensity,
    double Lq,
    double L,
    double Wq,
    double W,
    double P0,
    double Pwait,
    double Ca = 1.0,
    double Cs = 1.0,
    string ModelName = "M/M/1",
    string FormulaUsed = "",
    bool HasExactStateProbabilities = false,
    int CapacityK = 0,
    double BlockingProbability = 0.0,
    double EffectiveLambda = 0.0)
{
    public static readonly QueueMetrics Empty = new(0, 0, 1, 0, 0, 0, 0, 0, 0, 1, 0);

    /// <summary>
    /// State probability P(n customers in system). Exact for M/M/1, M/M/s,
    /// and M/M/s/K (check <see cref="HasExactStateProbabilities"/>);
    /// returns NaN for general-distribution models.
    /// </summary>
    public double Pn(int n)
    {
        if (!HasExactStateProbabilities) return double.NaN;
        if (n < 0) return 0;

        if (CapacityK > 0)
        {
            if (n > CapacityK) return 0;
            if (S == 1)
            {
                // M/M/s/K with s = 1: P(n) = P0 · aⁿ (where a = λ/μ; works even for a ≥ 1)
                double a = TrafficIntensity;
                if (Math.Abs(a - 1.0) < 1e-12)
                    return 1.0 / (CapacityK + 1);
                return P0 * Math.Pow(a, n);
            }
            else
            {
                // M/M/s/K
                double a = TrafficIntensity;
                double rhoRaw = a / S;
                if (n < S)
                    return P0 * Math.Pow(a, n) / Factorial(n);
                return P0 * Math.Pow(a, S) / Factorial(S) * Math.Pow(rhoRaw, n - S);
            }
        }

        if (Rho >= 1.0) return 0;
        if (S == 1)
        {
            // M/M/1: P(n) = (1-ρ)·ρⁿ
            return (1.0 - Rho) * Math.Pow(Rho, n);
        }
        else
        {
            // M/M/s
            double a = TrafficIntensity;
            if (n < S)
                return P0 * Math.Pow(a, n) / Factorial(n);
            else
                // P0·aⁿ/(s!·sⁿ⁻ˢ) rewritten as P0·(aˢ/s!)·ρⁿ⁻ˢ so large n cannot overflow
                return P0 * Math.Pow(a, S) / Factorial(S) * Math.Pow(Rho, n - S);
        }
    }

    public static double Factorial(int n)
    {
        if (n <= 1) return 1.0;
        double f = 1.0;
        for (int i = 2; i <= n; i++) f *= i;
        return f;
    }
}
