using System.Globalization;
using FuelQ.Distributions;
using FuelQ.Models;
using FuelQ.Simulation;
using FuelQ.Statistics;
using FuelQ.Tests;

// FuelQ verification suite. Each check is tagged with the audit finding it covers (F1–F23).
// Run:  dotnet run --project Tests/FuelQ.Tests      (exit code 0 = all passed)

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var t = new TestRunner();

// ── Analytical solvers ────────────────────────────────────────────
t.Section("Analytical queue formulas");
{
    var mm1 = MM1Calculator.Calculate(1.8, 2.2).Metrics!;
    t.Near("F8", "M/M/1 λ=1.8, μ=2.2 /min → Wq = 2.045 min", mm1.Wq, 2.0455, 1e-3);

    var mms = MMsCalculator.Calculate(2, 1, 3).Metrics!;
    t.Near("—", "M/M/3 λ=2, μ=1 → Erlang-C Pw = 0.4444", mms.Pwait, 4.0 / 9.0, 1e-4);
    t.Near("—", "M/M/3 λ=2, μ=1 → Lq = 0.8889", mms.Lq, 8.0 / 9.0, 1e-4);

    var mg1Zero = MG1Calculator.Calculate(1.8, 2.2, 0.0).Metrics!;
    var mg1 = MG1Calculator.Calculate(1.8, 2.2, 0.45 * 0.45).Metrics!;
    t.Near("F8", "M/G/1 with σ = 0.45 min uses Var = σ² → Wq = 2.025 min", mg1.Wq, 2.0250, 1e-3);
    t.True("F8", "M/G/1 (σ = 0.45) has significantly higher wait than zero-variance M/G/1 (σ = 0)", mg1.Wq > mg1Zero.Wq * 1.5,
        $"M/G/1 Wq = {mg1.Wq:F3}, M/G/1(σ=0) Wq = {mg1Zero.Wq:F3}");

    var err = MMsCalculator.Calculate(1, 1, 51).Error ?? "";
    t.True("F18", "s > 50 error is not labelled 'UNSTABLE'", !err.Contains("UNSTABLE"), err);
}

// ── P(n) table (F2) ───────────────────────────────────────────────
t.Section("State probabilities P(n)");
{
    var mm1 = MM1Calculator.Calculate(1 / 3.0, 1 / 2.0).Metrics!;
    t.Near("F2", "M/M/1: Σ n·P(n) equals L", SumNPn(mm1), mm1.L, 1e-6);

    var mms = MMsCalculator.Calculate(0.9, 0.5, 2).Metrics!;
    t.Near("F2", "M/M/2: Σ n·P(n) equals L", SumNPn(mms), mms.L, 1e-6);

    var mg1 = MG1Calculator.Calculate(1 / 3.0, 1 / 2.0, 0.75).Metrics!;
    t.True("F2", "M/G/1 does not offer a (wrong) geometric P(n) table",
        !mg1.HasExactStateProbabilities && double.IsNaN(mg1.Pn(1)));
    foreach (var m in new[] {
        MGsCalculator.Calculate(0.9, 0.5, 2, 1).Metrics!,
        GG1Calculator.Calculate(0.3, 0.5, 4, 1).Metrics!,
        GGsCalculator.Calculate(0.9, 0.5, 2, 4, 1).Metrics! })
        t.True("F2", $"{m.ModelName} does not offer a P(n) table", !m.HasExactStateProbabilities);
}

// ── Uniform inputs (F3) ───────────────────────────────────────────
t.Section("Uniform service bounds");
{
    // Old default: mean box 2, bounds [1.5, 4.5] → true mean 3 → ρ = (1/3)·3 = 1 (unstable)
    var oldDefault = MG1Calculator.Calculate(1 / 3.0, 2.0 / (1.5 + 4.5), 9.0 / 12.0);
    t.True("F3", "Uniform[1.5, 4.5] with λ = 1/3 is correctly reported unstable", oldDefault.Error != null);

    var newDefault = MG1Calculator.Calculate(1 / 3.0, 2.0 / (1.0 + 3.0), 4.0 / 12.0).Metrics!;
    t.Near("F3", "New default Uniform[1, 3] gives ρ = 66.7%", newDefault.Rho, 2.0 / 3.0, 1e-9);
}

// ── Distribution samplers ─────────────────────────────────────────
t.Section("Distributions & inverse transforms");
{
    t.Near("F11", "Φ⁻¹(0.975) = 1.95996", NormalDistribution.InverseStandardCdf(0.975), 1.959964, 1e-5);
    t.Near("F11", "Φ⁻¹(0.01) = −2.32635", NormalDistribution.InverseStandardCdf(0.01), -2.326348, 1e-5);

    var g = new GammaDistribution(2, 1.5);
    t.Near("F11", "Gamma quantile inverts the CDF (u = 0.7)", g.CDF(g.Quantile(0.7)), 0.7, 1e-8);

    var rng = new Random(1);
    double[] ns = [.. Enumerable.Range(0, 400_000).Select(_ => new NormalDistribution(2, 0.5).Quantile(Uniform01(rng)))];
    t.Near("F11", "Normal(2, 0.5) via inverse transform: sample mean ≈ 2", ns.Average(), 2.0, 0.01);

    double[] gs = [.. Enumerable.Range(0, 100_000).Select(_ => g.Quantile(Uniform01(rng)))];
    t.Near("F11", "Gamma(2, 1.5) via inverse transform: sample mean ≈ 3", gs.Average(), 3.0, 0.03);

    double[] clipped = [.. Enumerable.Range(0, 400_000).Select(_ => new NormalDistribution(2, 1.5).Sample(rng))];
    t.True("F9", "Normal(2, 1.5) clipping at 0 shifts the mean up (documented limitation)",
        clipped.Average() > 2.03, $"sample mean = {clipped.Average():F3}");

    var (gm, gv) = GeneralDESimulator.Moments(new DistConfig(DistType.Gamma, 2, 1.5));
    t.True("F19", "Gamma moments use k·θ and k·θ² (not Normal's)", gm == 3.0 && gv == 4.5, $"mean {gm}, var {gv}");
}

// ── Simulation engine (F1, F10, F11, F12) ─────────────────────────
t.Section("Simulation engine");
{
    // Heavy traffic M/M/1, ρ = 0.8
    var heavy = GeneralDESimulator.Run(new DESSimConfig(1, TimeUnitType.Minutes, 200_000, 1e12, 7,
        new DistConfig(DistType.Exponential, 1.25), new DistConfig(DistType.Exponential, 1.0)));

    t.True("F1", "Max queue length is no longer stuck at 0", heavy.MaxQueueLength > 0, $"max = {heavy.MaxQueueLength}");
    t.True("F1", "Q(t) timeline never goes backwards in time",
        heavy.QueueTimeline.Zip(heavy.QueueTimeline.Skip(1)).All(p => p.Second.Time >= p.First.Time));
    t.True("F1", "Q(t) never negative", heavy.QueueTimeline.All(p => p.QLen >= 0));
    t.True("F1", "Hourly peak queue is no longer always 0", heavy.HourlyRows.Any(h => h.PeakQueueLength > 0));

    double littleLq = heavy.AvgWaitingTime / heavy.AvgInterarrivalTime; // λ̂·Wq
    t.Near("F1", "Time-average Lq from Q(t) matches λ·Wq (within 1%)", heavy.AvgQueueLength, littleLq, 0.01 * littleLq);
    t.Near("F1", "Lq matches M/M/1 theory 3.2 (within 5%)", heavy.AvgQueueLength, 3.2, 0.16);

    // Brute-force check of queue length seen on arrival
    var rows = heavy.CustomerRows.Take(3000).ToList();
    int mismatches = 0, bruteMax = 0;
    for (int i = 0; i < rows.Count; i++)
    {
        int q = 0;
        for (int j = 0; j < i; j++)
            if (rows[j].TimeServiceBegins > rows[i].ArrivalTime) q++;
        bruteMax = Math.Max(bruteMax, q);
        if (q != rows[i].QueueLengthOnArrival) mismatches++;
    }
    t.True("F1", "Queue-on-arrival matches a brute-force count (first 3,000 vehicles)", mismatches == 0,
        $"{mismatches} mismatches");

    // Default Simulator screen: 2 pumps, Exp(3) arrivals, Exp(2) service, 20,000 vehicles, seed 42
    var def = GeneralDESimulator.Run(new DESSimConfig(2, TimeUnitType.Minutes, 20_000, 10_000_000, 42,
        new DistConfig(DistType.Exponential, 3.0), new DistConfig(DistType.Exponential, 2.0)));
    var wqRow = def.ComparisonRows.First(r => r.Symbol == "Wq");
    double wqErr = double.Parse(wqRow.ErrorDelta.TrimEnd('%'));
    t.True("F10", "Default run: Wq error vs M/M/2 theory is small (< 10%)", wqErr < 10, $"Wq error = {wqRow.ErrorDelta}");
    t.True("F10", "Default run is not cut short by the duration cap",
        !def.StoppedByDurationCap && def.TotalCustomersServed == 20_000);

    var capped = GeneralDESimulator.Run(new DESSimConfig(2, TimeUnitType.Minutes, 25, 20, 42,
        new DistConfig(DistType.Exponential, 3.0), new DistConfig(DistType.Exponential, 2.0)));
    t.True("F10", "Hitting the duration cap is reported", capped.StoppedByDurationCap);

    var little = def.ComparisonRows.FirstOrDefault(r => r.Symbol == "L = λW");
    t.True("F12", "Little's Law check row compares measured L with λ·W (within 1%)",
        little != null && double.Parse(little.ErrorDelta.TrimEnd('%')) < 1, little?.ErrorDelta ?? "missing");

    // Every displayed random number must reproduce its value
    var normal = GeneralDESimulator.Run(new DESSimConfig(1, TimeUnitType.Minutes, 500, 1e9, 3,
        new DistConfig(DistType.Normal, 3.0, 0.8), new DistConfig(DistType.Gamma, 2.0, 0.5)));
    var nd = new NormalDistribution(3.0, 0.8);
    var gd = new GammaDistribution(2.0, 0.5);
    t.True("F11", "Normal arrivals: each interarrival time = F⁻¹(displayed R_A)",
        normal.CustomerRows.All(r => Math.Abs(nd.Quantile(r.ArrivalRandom) - r.InterarrivalTime) < 1e-3));
    t.True("F11", "Gamma service: each service time = F⁻¹(displayed R_S)",
        normal.CustomerRows.All(r => Math.Abs(gd.Quantile(r.ServiceRandom) - r.ServiceTime) < 1e-3));
}

// ── Statistics (F5, F7, F20) ──────────────────────────────────────
t.Section("Chi-square & outliers");
{
    t.Near("F20", "χ² critical value df = 8, α = 0.05 = 15.507", ChiSquareGoodnessOfFit.ChiSquareCritical(8, 0.05), 15.507, 0.002);
    t.Near("F20", "χ² critical value df = 1, α = 0.05 = 3.841", ChiSquareGoodnessOfFit.ChiSquareCritical(1, 0.05), 3.841, 0.002);
    t.Near("F20", "χ² CDF(2, df = 2) = 1 − e⁻¹", ChiSquareGoodnessOfFit.ChiSquareCDF(2, 2), 1 - Math.Exp(-1), 1e-9);

    var data = DatasetIngestionEngine.Generate(2026);
    t.Throws("F20", "k = 2 bins is rejected instead of dividing by zero", () => ChiSquareGoodnessOfFit.Run(data, k: 2));
    t.Throws("F20", "Empty dataset is rejected instead of returning NaN", () => ChiSquareGoodnessOfFit.Run([]));

    var before = ChiSquareGoodnessOfFit.Run(data);
    int flagged = OutlierDetector.Detect(data);
    var after = ChiSquareGoodnessOfFit.Run(data);
    t.True("F7", "χ² uses all inter-arrivals, even after outlier detection", before.ChiSquareStat == after.ChiSquareStat);
    t.True("F7", "IQR rule is applied to service durations only",
        data.Where(r => r.IsOutlier).All(r => IsServiceOutlier(data, r)), $"{flagged} flagged");

    t.Info($"Synthetic baseline (seed 2026): χ² = {before.ChiSquareStat:F2}, df = {before.DegreesOfFreedom}, " +
           $"critical = {before.CriticalValue:F3}, p = {before.PValue:F3}");

    // Synthetic baseline must reject H₀ across all candidate distributions (IAT & Service Time)
    foreach (var d in Enum.GetValues<ChiSquareGoodnessOfFit.CandidateDistribution>())
    {
        var synIat = ChiSquareGoodnessOfFit.Run(data, ChiSquareGoodnessOfFit.TargetMetric.InterArrivalTime, d);
        t.True("SYN", $"Synthetic baseline rejects H₀ for IAT / {d}", !synIat.H0Accepted,
            $"χ²={synIat.ChiSquareStat:F2} ≥ {synIat.CriticalValue:F3}, p={synIat.PValue:F3}");
        if (d != ChiSquareGoodnessOfFit.CandidateDistribution.Poisson)
        {
            var synSvc = ChiSquareGoodnessOfFit.Run(data, ChiSquareGoodnessOfFit.TargetMetric.ServiceDuration, d);
            t.True("SYN", $"Synthetic baseline rejects H₀ for Service Time / {d}", !synSvc.H0Accepted,
                $"χ²={synSvc.ChiSquareStat:F2} ≥ {synSvc.CriticalValue:F3}, p={synSvc.PValue:F3}");
        }
    }

    // The Audit page must quote exactly what the code computes on the default Group G dataset (F4/F5)
    var defaultFieldChi = ChiSquareGoodnessOfFit.Run(DatasetIngestionEngine.LoadEmbeddedFieldDataset());
    string audit = File.ReadAllText(Path.Combine(RepoRoot(), "Views", "PromptAuditView.xaml"));
    t.True("F4", $"Audit page quotes the computed χ² = {defaultFieldChi.ChiSquareStat:F2}", audit.Contains($"χ² = {defaultFieldChi.ChiSquareStat:F2}"));
    t.True("F4", $"Audit page quotes the computed p = {defaultFieldChi.PValue:F3}", audit.Contains($"p = {defaultFieldChi.PValue:F3}"));
    t.True("F4", "Audit page no longer quotes χ² = 9.14 / p = 0.329", !audit.Contains("9.14") && !audit.Contains("0.329"));
    t.True("F5", "Audit page calls the dataset synthetic", audit.Contains("synthetic", StringComparison.OrdinalIgnoreCase));

    double bikeFaster = (85.0 - 35.0) / 85.0 * 100;                        // 58.8%
    double mixLower = (1 - (0.7 * 35 + 0.3 * 85) / 85.0) * 100;             // 41.2%
    t.True("F4", $"Audit page quotes bikes {bikeFaster:F1}% faster", audit.Contains($"{bikeFaster:F1}%"));
    t.True("F4", $"Audit page quotes the mix lowering utilisation by {mixLower:F0}%", audit.Contains($"{mixLower:F0}%"));

    string comparison = File.ReadAllText(Path.Combine(RepoRoot(), "Views", "ModelComparisonView.xaml.cs"))
                      + File.ReadAllText(Path.Combine(RepoRoot(), "Views", "ModelComparisonView.xaml"));
    t.True("F4", "No hard-coded 'Confidence 99.4%' / 'Calibration Delta' labels", !comparison.Contains("99.4") && !comparison.Contains("Calibration Delta"));
}

// ── Forecourt simulator (F13, F21) ────────────────────────────────
t.Section("Forecourt simulator");
{
    var sim = ForecourtSimulator.Run(ForecourtConfig.Default with { SimDurationSeconds = 36_000, NumServers = 4 });
    var arrivals = sim.Logs.Where(l => l.EventType == "Arrival").ToList();
    double posShare = arrivals.Count(l => l.PaymentPath == "4A-POS") / (double)arrivals.Count;
    t.Near("F13", "Only card/QR payers use the POS lane (≈ 15% of vehicles)", posShare, 0.15, 0.02);
    t.True("F13", "Cash-paying cars use the 4B cash lane",
        arrivals.Any(l => l.VehicleType == "Car" && l.PaymentPath == "4B-Cash"));
    t.True("F21", "Pump utilisation stays within [0, 1]", sim.ServerUtilization.All(u => u is >= 0 and <= 1));
    t.True("F21", "Queued-vehicle notes count the vehicles ahead",
        sim.Logs.Where(l => l.EventType == "Queued").All(l => l.Notes.Contains("ahead")));
}

// ── Extended analytical calculators (M/M/s/K, Priority M/M/1) ──
t.Section("Extended analytical calculators");
{
    // M/M/s/K with s = 1, ρ = 1 (λ = μ = 2, K = 5) → uniform P(n) = 1/6, L = K/2 = 2.5
    var mmsk1Eq = MMsKCalculator.Calculate(2.0, 2.0, 1, 5).Metrics!;
    t.Near("EXT", "M/M/1/5 via MMsKCalculator (ρ=1): P0 = P_K = 1/6", mmsk1Eq.BlockingProbability, 1.0 / 6.0, 1e-9);
    t.Near("EXT", "M/M/1/5 via MMsKCalculator (ρ=1): L = K/2 = 2.5", mmsk1Eq.L, 2.5, 1e-9);
    t.Near("EXT", "M/M/1/5 via MMsKCalculator (ρ=1): λ_eff = λ(1−P_K) = 5/3", mmsk1Eq.EffectiveLambda, 5.0 / 3.0, 1e-9);

    // M/M/s/K with s = 1 textbook: λ = 2, μ = 3, K = 4 (a = 2/3)
    var mmsk1 = MMsKCalculator.Calculate(2.0, 3.0, 1, 4).Metrics!;
    t.Near("EXT", "M/M/1/4 via MMsKCalculator (λ=2, μ=3): P0 = 81/211", mmsk1.P0, 81.0 / 211.0, 1e-9);
    t.Near("EXT", "M/M/1/4 via MMsKCalculator (λ=2, μ=3): P_K = 16/211", mmsk1.BlockingProbability, 16.0 / 211.0, 1e-9);
    t.Near("EXT", "M/M/1/4 via MMsKCalculator: Σ n·P(n) equals L", SumNPn(mmsk1), mmsk1.L, 1e-9);

    // M/M/2/4 textbook: λ = 2, μ = 1 (a = 2, ρ = 1)
    // Unnormalized weights: c0=1, c1=2, c2=2, c3=2, c4=2 → sum = 9 → P0 = 1/9, P4 = 2/9
    // L = (0*1 + 1*2 + 2*2 + 3*2 + 4*2)/9 = 20/9, Lq = (1*2 + 2*2)/9 = 6/9 = 2/3
    var mmsk2 = MMsKCalculator.Calculate(2.0, 1.0, 2, 4).Metrics!;
    t.Near("EXT", "M/M/2/4 (λ=2, μ=1): P0 = 1/9", mmsk2.P0, 1.0 / 9.0, 1e-9);
    t.Near("EXT", "M/M/2/4 (λ=2, μ=1): P_K = 2/9", mmsk2.BlockingProbability, 2.0 / 9.0, 1e-9);
    t.Near("EXT", "M/M/2/4 (λ=2, μ=1): L = 20/9", mmsk2.L, 20.0 / 9.0, 1e-9);
    t.Near("EXT", "M/M/2/4 (λ=2, μ=1): Lq = 2/3", mmsk2.Lq, 2.0 / 3.0, 1e-9);
    t.Near("EXT", "M/M/2/4: Σ n·P(n) equals L", SumNPn(mmsk2), mmsk2.L, 1e-9);

    // Non-preemptive Cobham M/M/1 Priority: λ = 0.8, μ = 1.0, 2 equal classes (λ1=0.4, λ2=0.4)
    // W0 = ρ/μ = 0.8; σ1 = 0.4, σ2 = 0.8
    // Wq1 = 0.8 / (1 * 0.6) = 4/3; Wq2 = 0.8 / (0.6 * 0.2) = 20/3
    // Overall Wq = 0.5*(4/3) + 0.5*(20/3) = 4.0 == M/M/1 Wq (Kleinrock conservation!)
    var prio2 = MM1PriorityCalculator.Calculate(0.8, 1.0, [(1, "High", 0.5), (2, "Low", 0.5)]).Metrics!;
    t.Near("EXT", "Cobham M/M/1 Priority: Wq1 = 4/3", prio2.Classes[0].Wq, 4.0 / 3.0, 1e-9);
    t.Near("EXT", "Cobham M/M/1 Priority: Wq2 = 20/3", prio2.Classes[1].Wq, 20.0 / 3.0, 1e-9);
    t.Near("EXT", "Cobham M/M/1 Priority obeys Kleinrock conservation (overall Wq = M/M/1 Wq = 4.0)",
        prio2.Overall.Wq, MM1Calculator.Calculate(0.8, 1.0).Metrics!.Wq, 1e-9);
}

// ── Priority DES, Preemptive-Resume work conservation, Deterministic & Finite K ──
t.Section("Priority DES, Deterministic & Finite Capacity K");
{
    var classes3 = DESSimConfig.DefaultPriorityClasses;

    // 1. Non-preemptive priority DES (M/M/1, λ = 0.8, μ = 1.0)
    var npSim = GeneralDESimulator.Run(new DESSimConfig(
        1, TimeUnitType.Minutes, 20_000, 1e9, 42,
        new DistConfig(DistType.Exponential, 1.25),
        new DistConfig(DistType.Exponential, 1.0),
        QueueDiscipline.PriorityNonPreemptive,
        classes3));

    t.True("PRIO", "Non-preemptive priority populates 3 per-priority KPI rows", npSim.PriorityKpis?.Count == 3);
    double npWq1 = npSim.PriorityKpis![0].AvgWq;
    double npWq2 = npSim.PriorityKpis![1].AvgWq;
    double npWq3 = npSim.PriorityKpis![2].AvgWq;
    t.True("PRIO", "Non-preemptive: High-priority Avg Wq ≤ Medium ≤ Low",
        npWq1 <= npWq2 && npWq2 <= npWq3,
        $"Wq1={npWq1:F3}, Wq2={npWq2:F3}, Wq3={npWq3:F3}");
    t.True("PRIO", "Non-preemptive: zero preemptions occur",
        npSim.CustomerRows.All(r => r.PreemptedCount == 0));

    // Check against Cobham theoretical Wq for P1 and P3 (within 15% Monte Carlo tolerance)
    var cobham = MM1PriorityCalculator.Calculate(0.8, 1.0,
        classes3.Select(c => (c.Priority, c.Name, c.Probability)).ToList()).Metrics!;
    t.Near("PRIO", "Non-preemptive P1 Avg Wq matches Cobham theory (within 15%)",
        npWq1, cobham.Classes[0].Wq, 0.15 * cobham.Classes[0].Wq);
    t.True("PRIO", "Theoretical comparison includes Cobham per-class Wq(P1)",
        npSim.ComparisonRows.Any(r => r.Symbol == "Wq(P1)"));

    // 2. Preemptive-resume priority DES (M/M/1, λ = 0.8, μ = 1.0)
    var prSim = GeneralDESimulator.Run(new DESSimConfig(
        1, TimeUnitType.Minutes, 20_000, 1e9, 42,
        new DistConfig(DistType.Exponential, 1.25),
        new DistConfig(DistType.Exponential, 1.0),
        QueueDiscipline.PriorityPreemptiveResume,
        classes3));

    double prWq1 = prSim.PriorityKpis![0].AvgWq;
    double prWq2 = prSim.PriorityKpis![1].AvgWq;
    double prWq3 = prSim.PriorityKpis![2].AvgWq;
    t.True("PRIO", "Preemptive-resume: High-priority Avg Wq ≤ Medium ≤ Low",
        prWq1 <= prWq2 && prWq2 <= prWq3,
        $"Wq1={prWq1:F3}, Wq2={prWq2:F3}, Wq3={prWq3:F3}");
    t.True("PRIO", "Preemptive-resume: preemptions actually occur under load",
        prSim.CustomerRows.Any(r => r.PreemptedCount > 0),
        $"total preemptions = {prSim.CustomerRows.Sum(r => r.PreemptedCount)}");

    // Work conservation: for every customer, W - Wq == ServiceTime, and total busy time == Σ ServiceTime
    bool workPerCustomerOk = prSim.CustomerRows.All(r => Math.Abs((r.TimeInSystem - r.WaitingTime) - r.ServiceTime) < 1e-2);
    double sumService = prSim.CustomerRows.Sum(r => r.ServiceTime);
    double busyFromUtil = prSim.ServerUtilization * prSim.TotalSimTime; // s = 1
    t.True("PRIO", "Preemptive-resume conserves service work per customer (W − Wq = S)", workPerCustomerOk);
    t.Near("PRIO", "Preemptive-resume conserves total server busy work (ρ·T = Σ S)",
        busyFromUtil, sumService, 0.005 * sumService);

    // 3. Deterministic service (M/G/1 with σ = 0)
    var detSim = GeneralDESimulator.Run(new DESSimConfig(
        1, TimeUnitType.Minutes, 20_000, 1e9, 11,
        new DistConfig(DistType.Exponential, 1.25),
        new DistConfig(DistType.Deterministic, 1.0)));
    var detTheo = MG1Calculator.Calculate(0.8, 1.0, 0.0).Metrics!;
    t.Near("EXT", "Deterministic service DES Wq matches M/G/1(σ=0) theory (2.0) within 10%", detSim.AvgWaitingTime, detTheo.Wq, 0.10 * detTheo.Wq);
    t.True("EXT", "Deterministic service theoretical comparison labels M/G/1",
        detSim.ComparisonRows.Any(r => r.MetricName.Contains("M/G/1")));

    // 4. Finite capacity K (M/M/1/4, λ = 2, μ = 3 → P_K = 16/211 ≈ 7.58%)
    var mm1kSim = GeneralDESimulator.Run(new DESSimConfig(
        1, TimeUnitType.Minutes, 30_000, 1e9, 42,
        new DistConfig(DistType.Exponential, 0.5),
        new DistConfig(DistType.Exponential, 1.0 / 3.0),
        QueueDiscipline.FCFS,
        null,
        MaxQueueCapacity: 4));
    double simPk = (double)mm1kSim.BalkedCount / (mm1kSim.TotalCustomersServed + mm1kSim.BalkedCount);
    t.True("EXT", "Finite capacity K=4 blocks arrivals (BalkedCount > 0)", mm1kSim.BalkedCount > 0, $"balked = {mm1kSim.BalkedCount}");
    t.Near("EXT", "M/M/1/4 DES blocking probability P_K matches theory (7.58% ± 1%)", simPk, 16.0 / 211.0, 0.01);
    t.True("EXT", "M/M/1/4 theoretical comparison includes P_K and λ_eff",
        mm1kSim.ComparisonRows.Any(r => r.Symbol == "P_K") && mm1kSim.ComparisonRows.Any(r => r.Symbol == "λ_eff"));
}

// ── Flexible CSV Ingestion ────────────────────────────────────────
t.Section("Flexible CSV loader");
{
    string tmpDir = Path.Combine(Path.GetTempPath(), $"fuelq_csv_test_{Guid.NewGuid():N}");
    Directory.CreateDirectory(tmpDir);
    try
    {
        // 1. Minimal 2-column CSV with alias headers
        string csv2 = Path.Combine(tmpDir, "two_col.csv");
        File.WriteAllText(csv2, "IAT (sec),Service_Time\n12.5,40.0\n8.0,35.5\n15.2,90.0\n");
        var r2 = DatasetIngestionEngine.LoadFromCsv(csv2);
        t.True("CSV", "2-column aliased CSV loads all 3 rows", r2.Count == 3);
        t.Near("CSV", "2-column CSV parses IAT and ServiceDuration", r2[0].InterArrivalTime + r2[0].ServiceDuration, 52.5, 1e-6);
        t.True("CSV", "2-column CSV auto-fills default VehicleId", r2[0].VehicleId == "VEH-001");

        // 2. Headerless 2-column numeric CSV
        string csvNoHdr = Path.Combine(tmpDir, "headerless.csv");
        File.WriteAllText(csvNoHdr, "10.0,30.0\n20.0,45.0\n");
        var rNoHdr = DatasetIngestionEngine.LoadFromCsv(csvNoHdr);
        t.True("CSV", "Headerless 2-column CSV preserves first row as data", rNoHdr.Count == 2 && rNoHdr[0].InterArrivalTime == 10.0);

        // 3. ArrivalTime-only CSV derives IAT automatically
        string csvArr = Path.Combine(tmpDir, "arrivals.csv");
        File.WriteAllText(csvArr, "ID,ArrivalTime,ServiceTime\nV1,17:00:00,30\nV2,17:00:15,45\nV3,17:00:40,50\n");
        var rArr = DatasetIngestionEngine.LoadFromCsv(csvArr);
        t.True("CSV", "3-column ArrivalTime CSV loads all 3 rows", rArr.Count == 3);
        t.Near("CSV", "ArrivalTime CSV derives IAT = 15s for row 2", rArr[1].InterArrivalTime, 15.0, 1e-6);
        t.Near("CSV", "ArrivalTime CSV derives IAT = 25s for row 3", rArr[2].InterArrivalTime, 25.0, 1e-6);

        // 4. Classic 14-column CSV still loads identically
        string csv14 = Path.Combine(tmpDir, "full14.csv");
        File.WriteAllText(csv14,
            "VehicleId,VehicleType,ArrivalTime,InterArrivalTime,ServiceStartTime,ServiceDuration,DispensingDuration,PaymentMethod,FuelGrade,ExtraService,ReceiptIssued,ServiceEndTime,TotalSystemTime,IsOutlier\n" +
            "VEH-001,Bike,17:00:10,10.0,17:00:12,35.0,21.7,Cash,Petrol,None,False,17:00:47,37.0,False\n");
        var r14 = DatasetIngestionEngine.LoadFromCsv(csv14);
        t.True("CSV", "Classic 14-column CSV still loads identically",
            r14.Count == 1 && r14[0].VehicleType == "Bike" && r14[0].DispensingDuration == 21.7 && r14[0].TotalSystemTime == 37.0);
    }
    finally
    {
        if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, recursive: true);
    }
}

// ── Service-time & multi-distribution Chi-Square ──────────────────
t.Section("Service-time & multi-distribution Chi-Square");
{
    var baseline = DatasetIngestionEngine.Generate(2026);
    var svcExp = ChiSquareGoodnessOfFit.Run(baseline,
        ChiSquareGoodnessOfFit.TargetMetric.ServiceDuration,
        ChiSquareGoodnessOfFit.CandidateDistribution.Exponential);
    t.True("CHI", "Bimodal 70/30 synthetic service times reject Exponential H0",
        !svcExp.H0Accepted, $"χ² = {svcExp.ChiSquareStat:F2}, p = {svcExp.PValue:F3}");

    // True Normal sample should pass Normal χ² (df = 7)
    var rng = new Random(123);
    var normRecs = Enumerable.Range(0, 500)
        .Select(_ => new ForecourtObservationRecord { ServiceDuration = new NormalDistribution(60, 10).Sample(rng) })
        .ToList();
    var svcNorm = ChiSquareGoodnessOfFit.Run(normRecs,
        ChiSquareGoodnessOfFit.TargetMetric.ServiceDuration,
        ChiSquareGoodnessOfFit.CandidateDistribution.Normal);
    t.True("CHI", "Normal service sample passes Normal χ² (df = 7)",
        svcNorm.H0Accepted && svcNorm.DegreesOfFreedom == 7,
        $"χ² = {svcNorm.ChiSquareStat:F2}, crit = {svcNorm.CriticalValue:F2}, p = {svcNorm.PValue:F3}");

    // True Uniform sample should pass Uniform χ² (df = 7)
    var uniRng = new Random(42);
    var uniRecs = Enumerable.Range(0, 1000)
        .Select(_ => new ForecourtObservationRecord { ServiceDuration = 20 + uniRng.NextDouble() * 40 })
        .ToList();
    var svcUni = ChiSquareGoodnessOfFit.Run(uniRecs,
        ChiSquareGoodnessOfFit.TargetMetric.ServiceDuration,
        ChiSquareGoodnessOfFit.CandidateDistribution.Uniform);
    t.True("CHI", "Uniform service sample passes Uniform χ² (df = 7)",
        svcUni.H0Accepted && svcUni.DegreesOfFreedom == 7,
        $"χ² = {svcUni.ChiSquareStat:F2}, crit = {svcUni.CriticalValue:F2}, p = {svcUni.PValue:F3}");

    // True Gamma sample should pass Gamma χ² (df = 7)
    var gamRecs = Enumerable.Range(0, 500)
        .Select(_ => new ForecourtObservationRecord { ServiceDuration = new GammaDistribution(3, 15).Sample(rng) })
        .ToList();
    var svcGam = ChiSquareGoodnessOfFit.Run(gamRecs,
        ChiSquareGoodnessOfFit.TargetMetric.ServiceDuration,
        ChiSquareGoodnessOfFit.CandidateDistribution.Gamma);
    t.True("CHI", "Gamma service sample passes Gamma χ² (df = 7)",
        svcGam.H0Accepted && svcGam.DegreesOfFreedom == 7,
        $"χ² = {svcGam.ChiSquareStat:F2}, crit = {svcGam.CriticalValue:F2}, p = {svcGam.PValue:F3}");
}

// ── Review fixes (#2 skipped-row count, #3 period time-avg Lq, #4 forecourt MaxQ) ──
t.Section("Review fixes (#2, #3, #4)");
{
    // #2: Skipped malformed CSV rows are counted and reported
    string tmpCsv = Path.Combine(Path.GetTempPath(), $"fuelq_skip_test_{Guid.NewGuid():N}.csv");
    try
    {
        File.WriteAllText(tmpCsv, "IAT,ServiceTime\n10.5,30.0\nbad_row,not_a_number\n12.0,45.0\n");
        var loaded = DatasetIngestionEngine.LoadFromCsv(tmpCsv, out int skipped);
        t.True("FIX2", "Malformed CSV row is counted in skippedRows", loaded.Count == 2 && skipped == 1,
            $"loaded={loaded.Count}, skipped={skipped}");
    }
    finally
    {
        if (File.Exists(tmpCsv)) File.Delete(tmpCsv);
    }

    // #3: Period table AvgQueueLength is time-weighted Lq (for Deterministic D/D/1 where arrival=2, service=1, Lq=0 always)
    var dd1 = GeneralDESimulator.Run(new DESSimConfig(
        1, TimeUnitType.Minutes, 100, 1e6, 1,
        new DistConfig(DistType.Deterministic, 2.0),
        new DistConfig(DistType.Deterministic, 1.0)));
    t.True("FIX3", "Period table AvgQueueLength uses time-weighted Q(t) (D/D/1 with ρ=0.5 → 0)",
        dd1.HourlyRows.All(h => h.AvgQueueLength == 0.0 && h.PeakQueueLength == 0));

    // Also verify time-weighted period average matches overall AvgQueueLength closely on an M/M/1 run
    var mm1Run = GeneralDESimulator.Run(new DESSimConfig(
        1, TimeUnitType.Minutes, 2_000, 1e6, 7,
        new DistConfig(DistType.Exponential, 1.25),
        new DistConfig(DistType.Exponential, 1.0)));
    double periodWeightedLq = mm1Run.HourlyRows.Take(mm1Run.HourlyRows.Count - 1).Average(h => h.AvgQueueLength);
    t.Near("FIX3", "Mean of full-period time-weighted Lq matches overall AvgQueueLength (within 5%)",
        periodWeightedLq, mm1Run.AvgQueueLength, 0.05 * mm1Run.AvgQueueLength + 0.05);

    // #4: Forecourt MaxQueueLength is 0 when no vehicle ever waits (very low arrival rate, 10 pumps)
    var lightForecourt = ForecourtSimulator.Run(ForecourtConfig.Default with
    {
        ArrivalRate = 1.0 / 600.0, // 1 vehicle every 10 minutes
        NumServers = 10,
        SimDurationSeconds = 3600,
        RandomSeed = 42
    });
    t.True("FIX4", "Forecourt MaxQueueLength is 0 when no vehicle waits (no arrival-spike artifact)",
        lightForecourt.AverageWaitingTime == 0.0 && lightForecourt.MaxQueueLength == 0,
        $"avgWq={lightForecourt.AverageWaitingTime:F2}, maxQ={lightForecourt.MaxQueueLength}");

    // #1: Saturated forecourt counts wait of vehicles still queued at SimDurationSeconds
    var saturatedForecourt = ForecourtSimulator.Run(ForecourtConfig.Default with
    {
        ArrivalRate = 0.25, // 15 veh/min into 1 pump → heavily saturated
        NumServers = 1,
        SimDurationSeconds = 300,
        RandomSeed = 42
    });
    t.True("FIX1", "Saturated forecourt reports positive wait including end-of-run queued vehicles",
        saturatedForecourt.AverageWaitingTime > 50.0 && saturatedForecourt.MaxQueueLength > 10,
        $"avgWq={saturatedForecourt.AverageWaitingTime:F1}s, maxQ={saturatedForecourt.MaxQueueLength}");

    // #5: Time-window shift filter splits morning vs evening peak cleanly
    var multiShift = new List<ForecourtObservationRecord>
    {
        new() { ArrivalTime = "08:15:00", InterArrivalTime = 30 },
        new() { ArrivalTime = "10:45:00", InterArrivalTime = 25 },
        new() { ArrivalTime = "18:10:00", InterArrivalTime = 12 },
        new() { ArrivalTime = "22:30:00", InterArrivalTime = 40 }
    };
    var morning = DatasetIngestionEngine.FilterByTimeWindow(multiShift, 6, 12);
    var night   = DatasetIngestionEngine.FilterByTimeWindow(multiShift, 21, 6);
    t.True("FIX5", "Time-window filter isolates Morning (2) and Night wraparound (1) shifts",
        morning.Count == 2 && night.Count == 1, $"morning={morning.Count}, night={night.Count}");
}

// ── Embedded Group G Field Dataset ────────────────────────────────
t.Section("Group G field dataset (built-in)");
{
    var field = DatasetIngestionEngine.LoadEmbeddedFieldDataset();
    t.True("FIELD", "Built-in field dataset loads all 300 observations", field.Count == 300, $"count={field.Count}");
    t.True("FIELD", "All inter-arrival times are non-negative and service durations are positive",
        field.All(r => r.InterArrivalTime >= 0 && r.ServiceDuration > 0));

    var observers = field.Select(r => r.FuelGrade).Distinct().ToHashSet();
    string[] expectedMembers = ["Ahmed", "Ali", "Haziq", "Hasan", "Abeer", "Noman", "Usama"];
    t.True("FIELD", "All 7 Group G members are listed in Recorded By and Server column is clean",
        expectedMembers.All(m => observers.Contains(m)) &&
        field.All(r => r.PaymentMethod is "Server 1" or "Server 2" or "Server 3" or "Server 4"),
        string.Join(", ", observers.Order()));

    int morn = DatasetIngestionEngine.FilterByTimeWindow(field, 6, 12).Count;
    int aft  = DatasetIngestionEngine.FilterByTimeWindow(field, 12, 17).Count;
    int eve  = DatasetIngestionEngine.FilterByTimeWindow(field, 17, 20).Count;
    int ngt  = DatasetIngestionEngine.FilterByTimeWindow(field, 20, 6).Count;
    t.True("FIELD", "All 4 recorded shifts sum to 300 (43 + 100 + 107 + 50)",
        morn == 43 && aft == 100 && eve == 107 && ngt == 50,
        $"Morning={morn}, Afternoon={aft}, Evening={eve}, Night={ngt}");

    double bikePct = field.Count(r => r.VehicleType == "Bike") / (double)field.Count;
    t.Near("FIELD", "Observed fleet mix is ≈ 70% motorbikes (69.7%)", bikePct, 0.70, 0.01);

    var chiField = ChiSquareGoodnessOfFit.Run(field);
    t.True("FIELD", "Chi-Square accepts H₀ (Exponential IAT) on default Group G field dataset",
        chiField.H0Accepted && chiField.PValue > 0.05,
        $"χ²={chiField.ChiSquareStat:F2} < {chiField.CriticalValue:F3}, p={chiField.PValue:F3}");

    var chiPoisson = ChiSquareGoodnessOfFit.Run(field, ChiSquareGoodnessOfFit.TargetMetric.InterArrivalTime, ChiSquareGoodnessOfFit.CandidateDistribution.Poisson);
    t.True("FIELD", "Chi-Square accepts H₀ (Poisson Arrivals/min) on default Group G field dataset",
        chiPoisson.H0Accepted && chiPoisson.PValue > 0.05,
        $"χ²={chiPoisson.ChiSquareStat:F2} < {chiPoisson.CriticalValue:F3}, p={chiPoisson.PValue:F3} ({chiPoisson.ParameterSummary})");

    var chiSvcGamma = ChiSquareGoodnessOfFit.Run(field, ChiSquareGoodnessOfFit.TargetMetric.ServiceDuration, ChiSquareGoodnessOfFit.CandidateDistribution.Gamma);
    t.True("FIELD", "Chi-Square accepts H₀ (Gamma Service Time) on default Group G field dataset",
        chiSvcGamma.H0Accepted && chiSvcGamma.PValue > 0.05,
        $"χ²={chiSvcGamma.ChiSquareStat:F2} < {chiSvcGamma.CriticalValue:F3}, p={chiSvcGamma.PValue:F3} ({chiSvcGamma.ParameterSummary})");

    var chiSvcNormal = ChiSquareGoodnessOfFit.Run(field, ChiSquareGoodnessOfFit.TargetMetric.ServiceDuration, ChiSquareGoodnessOfFit.CandidateDistribution.Normal);
    t.True("FIELD", "Chi-Square accepts H₀ (Normal Service Time) on default Group G field dataset",
        chiSvcNormal.H0Accepted && chiSvcNormal.PValue > 0.05,
        $"χ²={chiSvcNormal.ChiSquareStat:F2} < {chiSvcNormal.CriticalValue:F3}, p={chiSvcNormal.PValue:F3} ({chiSvcNormal.ParameterSummary})");

    var chiIatGamma = ChiSquareGoodnessOfFit.Run(field, ChiSquareGoodnessOfFit.TargetMetric.InterArrivalTime, ChiSquareGoodnessOfFit.CandidateDistribution.Gamma);
    t.True("FIELD", "Chi-Square accepts H₀ (Gamma IAT) on default Group G field dataset",
        chiIatGamma.H0Accepted && chiIatGamma.PValue > 0.05,
        $"χ²={chiIatGamma.ChiSquareStat:F2} < {chiIatGamma.CriticalValue:F3}, p={chiIatGamma.PValue:F3}");

    // Loading Shell_Maskan_Field_Observations.csv from disk must produce identical χ² and wait/system times
    var csvLoaded = DatasetIngestionEngine.LoadFromCsv(Path.Combine(RepoRoot(), "Shell_Maskan_Field_Observations.csv"));
    var chiCsv = ChiSquareGoodnessOfFit.Run(csvLoaded);
    var chiCsvPoisson = ChiSquareGoodnessOfFit.Run(csvLoaded, ChiSquareGoodnessOfFit.TargetMetric.InterArrivalTime, ChiSquareGoodnessOfFit.CandidateDistribution.Poisson);
    var chiCsvGamma = ChiSquareGoodnessOfFit.Run(csvLoaded, ChiSquareGoodnessOfFit.TargetMetric.ServiceDuration, ChiSquareGoodnessOfFit.CandidateDistribution.Gamma);
    t.True("FIELD", "Uploading Shell_Maskan_Field_Observations.csv matches built-in χ² (Exp, Poisson, Gamma) identically",
        csvLoaded.Count == 300 &&
        Math.Abs(chiCsv.ChiSquareStat - chiField.ChiSquareStat) < 1e-9 &&
        Math.Abs(chiCsvPoisson.ChiSquareStat - chiPoisson.ChiSquareStat) < 1e-9 &&
        Math.Abs(chiCsvGamma.ChiSquareStat - chiSvcGamma.ChiSquareStat) < 1e-9 &&
        chiCsv.H0Accepted && chiCsvPoisson.H0Accepted && chiCsvGamma.H0Accepted &&
        csvLoaded.Zip(field).All(p => p.First.WaitBeforeServiceMin == p.Second.WaitBeforeServiceMin && p.First.TimeInSystemMin == p.Second.TimeInSystemMin),
        $"Exp={chiCsv.ChiSquareStat:F2}, Poisson={chiCsvPoisson.ChiSquareStat:F2}, Gamma={chiCsvGamma.ChiSquareStat:F2}");
}

// ── Classroom Poisson CP-Table DES Mode ───────────────────────────
t.Section("Classroom Poisson CP-Table DES Mode");
{
    var cp289 = GeneralDESimulator.BuildPoissonCpTable(2.89);
    t.True("CP", "Poisson CP table for λ = 2.89 produces exactly 12 rows (x = 0..11) stopping at CP = 1.0000",
        cp289.Count == 12 && cp289[0].X == 0 && cp289[^1].X == 11 &&
        cp289[0].CpLookup == 0.0 && cp289[^1].CumulativeProbability == 1.0,
        $"rows={cp289.Count}, lastX={cp289[^1].X}, lastCP={cp289[^1].CumulativeProbability:F4}");

    bool contiguous = true;
    for (int i = 1; i < cp289.Count; i++)
    {
        if (Math.Abs(cp289[i].CpLookup - cp289[i - 1].CumulativeProbability) > 1e-9)
            contiguous = false;
    }
    t.True("CP", "CP lookup intervals are contiguous from 0.0000 to 1.0000", contiguous);

    var cpRun = GeneralDESimulator.Run(new DESSimConfig(
        NumServers: 1,
        TimeUnit: TimeUnitType.Minutes,
        CustomerLimit: 20_000, // must be overridden by CP table row count (12)
        DurationLimit: 10,     // must not truncate CP-table run
        RandomSeed: 42,
        ArrivalDist: new DistConfig(DistType.Exponential, 3.0),
        ServiceDist: new DistConfig(DistType.Exponential, 1.0 / 9.89),
        Mode: SimulationMode.StochasticCpTable,
        PoissonLambda: 2.89,
        RoundServiceTimes: false));

    t.True("CP", "Stochastic CP-Table run with λ = 2.89 serves exactly 12 customers and starts Customer 1 at t = 0",
        cpRun.TotalCustomersServed == 12 &&
        cpRun.CustomerRows.Count == 12 &&
        cpRun.PoissonCpTable != null && cpRun.PoissonCpTable.Count == 12 &&
        cpRun.CustomerRows[0].ArrivalTime == 0.0 &&
        cpRun.CustomerRows[0].InterarrivalTime == 0.0 &&
        cpRun.CustomerRows[0].ArrivalRandom == 0.0 &&
        cpRun.CustomerRows.All(r => r.InterarrivalTime >= 0 && r.InterarrivalTime <= 11 && r.InterarrivalTime == Math.Floor(r.InterarrivalTime)),
        $"served={cpRun.TotalCustomersServed}, c1Arr={cpRun.CustomerRows[0].ArrivalTime}");

    var cpRounded = GeneralDESimulator.Run(new DESSimConfig(
        NumServers: 2,
        TimeUnit: TimeUnitType.Minutes,
        CustomerLimit: 20_000,
        DurationLimit: 100,
        RandomSeed: 42,
        ArrivalDist: new DistConfig(DistType.Exponential, 3.0),
        ServiceDist: new DistConfig(DistType.Exponential, 9.89),
        Discipline: QueueDiscipline.PriorityNonPreemptive,
        Mode: SimulationMode.StochasticCpTable,
        PoissonLambda: 2.89,
        RoundServiceTimes: true));

    t.True("CP", "CP-Table mode supports Priority discipline and integer-rounded service times (12 customers)",
        cpRounded.TotalCustomersServed == 12 &&
        cpRounded.CustomerRows.All(r => r.ServiceTime >= 1.0 && r.ServiceTime == Math.Floor(r.ServiceTime)),
        $"served={cpRounded.TotalCustomersServed}");
}

return t.Summary();

// ── Helpers ───────────────────────────────────────────────────────
static double SumNPn(QueueMetrics m) => Enumerable.Range(0, 3000).Sum(n => n * m.Pn(n));

static double Uniform01(Random rng)
{
    double u;
    do u = rng.NextDouble(); while (u == 0.0);
    return u;
}

static bool IsServiceOutlier(List<ForecourtObservationRecord> data, ForecourtObservationRecord r)
{
    double[] svc = [.. data.Select(d => d.ServiceDuration).OrderBy(x => x)];
    var f = OutlierDetector.ComputeFences(svc);
    return r.ServiceDuration < f.Lower || r.ServiceDuration > f.Upper;
}

static string RepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null && !File.Exists(Path.Combine(dir.FullName, "FuelQ.csproj"))) dir = dir.Parent;
    return dir?.FullName ?? throw new DirectoryNotFoundException("FuelQ.csproj not found above the test binaries.");
}
