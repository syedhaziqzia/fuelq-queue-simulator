using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FuelQ.Models;

namespace FuelQ.Views;

public class StateProbabilityRow
{
    public int N { get; set; }
    public string PnStr { get; set; } = string.Empty;
    public string PctStr { get; set; } = string.Empty;
    public string CumStr { get; set; } = string.Empty;
}

public partial class QueuingModelsView : UserControl
{
    private string _currentModel = "MM1";
    private bool _loaded;
    private bool _syncingInputs; // true while code writes a derived value into an input box

    private static readonly Dictionary<string, string> ModelDescriptions = new()
    {
        ["MM1"]     = "M/M/1 · Single server. Poisson arrivals + Exponential service (both fixed). Exact formula: Lq = ρ²/(1−ρ).",
        ["MMS"]     = "M/M/s · Multi-server (s parallel pumps). Poisson arrivals + Exponential service. Exact Erlang-C formulas for P₀ and Pw.",
        ["MD1"]     = "M/D/1 · Single server with Deterministic (constant) service time D = 1/μ (σ = 0). Exact P-K special case: Lq = ρ²/[2(1−ρ)] (half of M/M/1).",
        ["MEK1"]    = "M/Ek/1 · Single server with Erlang-k service distribution (k phases, Cs² = 1/k). Exact formula: Lq = [(1+k)/(2k)] · ρ²/(1−ρ).",
        ["MG1"]     = "M/G/1 · Single server. Poisson arrivals + General service distribution (Uniform / Normal). Exact Pollaczek-Khinchine formula.",
        ["MGS"]     = "M/G/s · Multi-server. Poisson arrivals + General service distribution. Allen-Cunneen approximation: Wq ≈ [(1 + Cs²)/2] × Wq(M/M/s).",
        ["GG1"]     = "G/G/1 · Single server. General arrivals + General service. Kingman approximation: Wq ≈ [(Ca² + Cs²)/2] × [ρ/(1−ρ)] × E[S].",
        ["GGS"]     = "G/G/s · Multi-server. General arrivals + General service. Allen-Cunneen approximation: Wq ≈ [(Ca² + Cs²)/2] × Wq(M/M/s).",
        ["MM1K"]    = "M/M/1/K · Single server with finite system capacity K. Always stable; arrivals finding n = K are blocked with probability P_K (λ_eff = λ(1−P_K)).",
        ["MMSK"]    = "M/M/s/K · Multi-server (s pumps) with finite system capacity K (K ≥ s). Always stable; shows blocking probability P_K and effective arrival rate λ_eff.",
        ["MMINF"]   = "M/M/∞ · Infinite-server (ample servers / self-service). Always stable with zero queue wait (Lq = 0, Wq = 0, L = λ/μ, P(n) = Poisson(λ/μ)).",
        ["MM1PRIO"] = "M/M/1 Priority (Cobham Non-Preemptive) · Single server with priority classes (P1 highest). Computes exact per-class Wq_k, W_k and overall weighted averages."
    };

    private Button[] AllTabButtons =>
    [
        BtnMM1, BtnMMS, BtnMD1, BtnMEK1, BtnMG1, BtnMGS,
        BtnGG1, BtnGGS, BtnMM1K, BtnMMSK, BtnMMINF, BtnMM1PRIO
    ];

    public QueuingModelsView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            _loaded = true;
            UpdateModelUI();
            Recalculate();
        };
    }

    private void ModelTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string modelTag)
        {
            _currentModel = modelTag;
            UpdateTabStyles();
            UpdateModelUI();
            Recalculate();
        }
    }

    private void UpdateTabStyles()
    {
        var primary = (Style)FindResource("PrimaryButton");
        var secondary = (Style)FindResource("SecondaryButton");
        foreach (var b in AllTabButtons)
            b.Style = (b.Tag as string) == _currentModel ? primary : secondary;
    }

    private void UpdateModelUI()
    {
        TxtModelDescription.Text = ModelDescriptions.GetValueOrDefault(_currentModel, "");

        bool isMulti = _currentModel is "MMS" or "MGS" or "GGS" or "MMSK";
        PanelServers.Visibility = isMulti ? Visibility.Visible : Visibility.Collapsed;

        PanelErlangK.Visibility = _currentModel == "MEK1" ? Visibility.Visible : Visibility.Collapsed;
        PanelCapacityK.Visibility = _currentModel is "MM1K" or "MMSK" ? Visibility.Visible : Visibility.Collapsed;
        PanelCalcPriority.Visibility = _currentModel == "MM1PRIO" ? Visibility.Visible : Visibility.Collapsed;

        bool arrChoosable = _currentModel is "GG1" or "GGS";
        PanelArrivalChoice.Visibility = arrChoosable ? Visibility.Visible : Visibility.Collapsed;
        PanelArrivalFixed.Visibility = arrChoosable ? Visibility.Collapsed : Visibility.Visible;

        bool svcChoosable = _currentModel is "MG1" or "MGS" or "GG1" or "GGS";
        PanelServiceChoice.Visibility = svcChoosable ? Visibility.Visible : Visibility.Collapsed;
        PanelServiceFixed.Visibility = svcChoosable ? Visibility.Collapsed : Visibility.Visible;

        TxtServiceFixedLabel.Text = _currentModel switch
        {
            "MD1"  => "🔒 Deterministic Service Time (Constant D = 1/μ — Fixed Cs = 0.0)",
            "MEK1" => "🔒 Erlang-k Service Distribution (k phases — Cs = 1/√k)",
            _      => "🔒 Exponential Service Distribution (Fixed Cs = 1.0)"
        };

        UpdateDistFields();
    }

    private void ArrivalMode_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Recalculate();
    }

    private void ServiceMode_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        Recalculate();
    }

    private void ArrivalDist_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded) return;
        UpdateDistFields();
        Recalculate();
    }

    private void ServiceDist_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded) return;
        UpdateDistFields();
        Recalculate();
    }

    private void CalcPrioCount_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        bool three = RbCalcPrio3.IsChecked == true;
        RowCalcPrio3.Visibility = three ? Visibility.Visible : Visibility.Collapsed;
        Recalculate();
    }

    private void UpdateDistFields()
    {
        int arrIdx = CbArrivalDist.SelectedIndex;
        PanelArrivalUniform.Visibility = arrIdx == 1 ? Visibility.Visible : Visibility.Collapsed;
        PanelArrivalNormal.Visibility = arrIdx == 2 ? Visibility.Visible : Visibility.Collapsed;

        int svcIdx = CbServiceDist.SelectedIndex;
        PanelServiceUniform.Visibility = svcIdx == 1 ? Visibility.Visible : Visibility.Collapsed;
        PanelServiceNormal.Visibility = svcIdx == 2 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Param_Changed(object sender, EventArgs e)
    {
        if (!_loaded) return;
        Recalculate();
    }

    private void Calculate_Click(object sender, RoutedEventArgs e)
    {
        Recalculate();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        _currentModel = "MM1";
        UpdateTabStyles();

        CbTimeUnit.SelectedIndex = 0; // Minutes
        TbNumCustomers.Text = "1";
        RbArrivalMean.IsChecked = true;
        TbArrivalVal.Text = "3";
        RbServiceMean.IsChecked = true;
        TbServiceVal.Text = "2";
        TbNumServers.Text = "2";
        TbErlangK.Text = "3";
        TbCapacityK.Text = "10";

        RbCalcPrio3.IsChecked = true;
        RowCalcPrio3.Visibility = Visibility.Visible;
        TbCalcPrio1Name.Text = "Emergency / Ambulance";
        TbCalcPrio1Share.Text = "15";
        TbCalcPrio2Name.Text = "Fleet / VIP";
        TbCalcPrio2Share.Text = "25";
        TbCalcPrio3Name.Text = "Regular";
        TbCalcPrio3Share.Text = "60";

        CbArrivalDist.SelectedIndex = 0;
        TbArrUniformMin.Text = "2";
        TbArrUniformMax.Text = "4";
        TbArrNormalStd.Text = "1";
        TbArrNormalVar.Text = "1";

        CbServiceDist.SelectedIndex = 0;
        TbSvcUniformMin.Text = "1";
        TbSvcUniformMax.Text = "3";
        TbSvcNormalStd.Text = "1";
        TbSvcNormalVar.Text = "1";

        UpdateModelUI();
        Recalculate();
    }

    private void GoToSimulator_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow mainWin)
        {
            mainWin.NavigateTo(2); // Simulator
        }
    }

    private void Recalculate()
    {
        if (_syncingInputs) return;

        string unit = (CbTimeUnit.SelectedItem as ComboBoxItem)?.Content?.ToString() switch
        {
            "Seconds" => "sec",
            "Hours" => "hr",
            _ => "min"
        };

        // Distribution index per side: 0 = Exponential, 1 = Uniform, 2 = Normal (fixed models are always Exponential)
        int arrDist = _currentModel is "GG1" or "GGS" ? CbArrivalDist.SelectedIndex : 0;
        int svcDist = _currentModel is "MG1" or "MGS" or "GG1" or "GGS" ? CbServiceDist.SelectedIndex : 0;
        string? inputError = null;

        // Arrival mean and variance
        double lambda, arrVar;
        if (arrDist == 1)
        {
            var (mean, var, err) = UniformMoments(TbArrUniformMin.Text, TbArrUniformMax.Text, 2.0, 4.0, "interarrival");
            inputError ??= err;
            lambda = 1.0 / mean;
            arrVar = var;
            ShowDerivedValue(TbArrivalVal, RbArrivalMean.IsChecked == true ? mean : lambda);
        }
        else
        {
            bool arrParsed = double.TryParse(TbArrivalVal.Text, out double av);
            if (!arrParsed || av <= 0)
            {
                inputError ??= "Arrival value must be greater than 0.";
                av = 1.0;
            }
            lambda = RbArrivalMean.IsChecked == true ? 1.0 / av : av;
            arrVar = 1.0 / (lambda * lambda);
            if (arrDist == 2)
            {
                double std = double.TryParse(TbArrNormalStd.Text, out double ast) ? ast : 1.0;
                if (std < 0) inputError ??= "Standard deviation σ must be ≥ 0.";
                arrVar = std * std;
                ShowDerivedValue(TbArrNormalVar, arrVar);
            }
        }

        // Service mean and variance
        double mu, svcVar;
        if (svcDist == 1)
        {
            var (mean, var, err) = UniformMoments(TbSvcUniformMin.Text, TbSvcUniformMax.Text, 1.0, 3.0, "service");
            inputError ??= err;
            mu = 1.0 / mean;
            svcVar = var;
            ShowDerivedValue(TbServiceVal, RbServiceMean.IsChecked == true ? mean : mu);
        }
        else
        {
            bool svcParsed = double.TryParse(TbServiceVal.Text, out double sv);
            if (!svcParsed || sv <= 0)
            {
                inputError ??= "Service value must be greater than 0.";
                sv = 1.0;
            }
            mu = RbServiceMean.IsChecked == true ? 1.0 / sv : sv;
            svcVar = 1.0 / (mu * mu);
            if (svcDist == 2)
            {
                double std = double.TryParse(TbSvcNormalStd.Text, out double sst) ? sst : 1.0;
                if (std < 0) inputError ??= "Standard deviation σ must be ≥ 0.";
                svcVar = std * std;
                ShowDerivedValue(TbSvcNormalVar, svcVar);
            }
        }

        TbArrivalVal.IsReadOnly = arrDist == 1;
        TbServiceVal.IsReadOnly = svcDist == 1;
        UpdateHints(arrDist == 1, svcDist == 1);

        // Parse Servers, Erlang k, Capacity K
        int s = int.TryParse(TbNumServers.Text, out int svrs) ? Math.Max(1, svrs) : 1;
        if (_currentModel is "MM1" or "MD1" or "MEK1" or "MG1" or "GG1" or "MM1K" or "MM1PRIO") s = 1;

        int erlangK = int.TryParse(TbErlangK.Text, out int ek) ? ek : 3;
        int capK = int.TryParse(TbCapacityK.Text, out int ck) ? ck : 10;

        bool alwaysStable = _currentModel is "MM1K" or "MMSK" or "MMINF";
        double a = lambda / mu;
        double rho = _currentModel == "MMINF" ? 0.0 : lambda / (s * mu);

        TxtDerivedLambda.Text = $"{lambda:F4} /{unit}";
        TxtDerivedMu.Text = $"{mu:F4} /{unit}";
        TxtDerivedA.Text = $"{a:F4} Erlangs";
        TxtDerivedRho.Text = _currentModel == "MMINF" ? "0.0% (∞)" : $"{rho * 100:F1}%";

        TxtRhoTitle.Text = _currentModel == "MMINF"
            ? "UTILIZATION (∞ SERVERS)"
            : s > 1 ? "UTILIZATION (ρ = λ/(s·μ))" : "UTILIZATION (ρ = λ/μ)";
        TxtDerivedRho.Foreground = (!alwaysStable && rho >= 1.0) ? (Brush)FindResource("StatusRedText")
                                 : rho > 0.85 ? (Brush)FindResource("AccentOrange")
                                 : (Brush)FindResource("StatusGreenText");

        QueueMetrics? metrics = null;
        PriorityQueueMetrics? prioMetrics = null;
        string? error = null;

        switch (_currentModel)
        {
            case "MM1":
                (metrics, error) = MM1Calculator.Calculate(lambda, mu);
                break;
            case "MMS":
                (metrics, error) = MMsCalculator.Calculate(lambda, mu, s);
                break;
            case "MD1":
                (metrics, error) = MD1Calculator.Calculate(lambda, 1.0 / mu);
                break;
            case "MEK1":
                (metrics, error) = MEk1Calculator.Calculate(lambda, 1.0 / mu, erlangK);
                break;
            case "MG1":
                (metrics, error) = MG1Calculator.Calculate(lambda, mu, svcVar);
                break;
            case "MGS":
                (metrics, error) = MGsCalculator.Calculate(lambda, mu, s, svcVar);
                break;
            case "GG1":
                (metrics, error) = GG1Calculator.Calculate(lambda, mu, arrVar, svcVar);
                break;
            case "GGS":
                (metrics, error) = GGsCalculator.Calculate(lambda, mu, s, arrVar, svcVar);
                break;
            case "MM1K":
                (metrics, error) = MM1KCalculator.Calculate(lambda, mu, capK);
                break;
            case "MMSK":
                (metrics, error) = MMsKCalculator.Calculate(lambda, mu, s, capK);
                break;
            case "MMINF":
                (metrics, error) = MMInfCalculator.Calculate(lambda, mu);
                break;
            case "MM1PRIO":
                {
                    double p1 = double.TryParse(TbCalcPrio1Share.Text, out double v1) ? Math.Max(0, v1) : 15;
                    double p2 = double.TryParse(TbCalcPrio2Share.Text, out double v2) ? Math.Max(0, v2) : 25;
                    var clsList = new List<(int Priority, string Name, double Share)>
                    {
                        (1, string.IsNullOrWhiteSpace(TbCalcPrio1Name.Text) ? "Emergency / Ambulance" : TbCalcPrio1Name.Text.Trim(), p1),
                        (2, string.IsNullOrWhiteSpace(TbCalcPrio2Name.Text) ? "Fleet / VIP" : TbCalcPrio2Name.Text.Trim(), p2)
                    };
                    double sumShare = p1 + p2;
                    if (RbCalcPrio3.IsChecked == true)
                    {
                        double p3 = double.TryParse(TbCalcPrio3Share.Text, out double v3) ? Math.Max(0, v3) : 60;
                        clsList.Add((3, string.IsNullOrWhiteSpace(TbCalcPrio3Name.Text) ? "Regular" : TbCalcPrio3Name.Text.Trim(), p3));
                        sumShare += p3;
                    }
                    TxtCalcPrioSum.Text = $"Sum: {sumShare:F1}%";
                    TxtCalcPrioSum.Foreground = Math.Abs(sumShare - 100.0) < 0.05
                        ? (Brush)FindResource("StatusGreenText")
                        : (Brush)FindResource("AccentOrange");

                    (prioMetrics, error) = MM1PriorityCalculator.Calculate(lambda, mu, clsList);
                    metrics = prioMetrics?.Overall;
                    break;
                }
        }

        if (inputError != null) error = inputError;

        PanelFiniteCapResults.Visibility = Visibility.Collapsed;
        BorderCalcPriorityResults.Visibility = Visibility.Collapsed;

        // Update stability
        if (error != null || metrics == null || (!alwaysStable && rho >= 1.0))
        {
            bool unstable = inputError == null && !alwaysStable && rho >= 1.0;
            string none = unstable ? "∞" : "—";

            BorderStability.Background = (Brush)FindResource("StatusRedBg");
            FuelQ.Controls.Motion.SetPulsing(BorderStability, unstable);
            BorderStability.BorderBrush = (Brush)FindResource("StatusRedBorder");
            TxtStabilityTitle.Text = unstable ? "⚠ SYSTEM UNSTABLE  (ρ ≥ 1.0)" : "⚠ CANNOT COMPUTE";
            TxtStabilityTitle.Foreground = (Brush)FindResource("StatusRedText");
            TxtStabilityDetail.Text = error ?? $"Arrival rate exceeds service capacity (λ={lambda:F4} ≥ {s}×μ={s * mu:F4}). Queue grows without bound.";

            MetricLambda.Text = $"{lambda:F4}";
            MetricMu.Text = $"{mu:F4}";
            MetricA.Text = $"{a:F4}";
            MetricRho.Text = $"{rho * 100:F1}%";
            MetricP0.Text = unstable ? "0.0%" : "—";
            MetricPw.Text = unstable ? "100.0%" : "—";
            MetricLq.Text = none;
            MetricWq.Text = none;
            MetricL.Text = none;
            MetricW.Text = none;

            TxtFormulaBreakdown.Text = unstable
                ? "System is in non-stationary / saturated state. Infinite queue growth."
                : "No result: fix the input shown above.";
            TxtFormulaDetails.Text = unstable
                ? "Increase pump count (s) or service rate (μ) to restore stability."
                : string.Empty;
            GridStateProbabilities.ItemsSource = null;
            TxtPnUnavailable.Visibility = Visibility.Collapsed;
            return;
        }

        BorderStability.Background = (Brush)FindResource("StatusGreenBg");
        FuelQ.Controls.Motion.SetPulsing(BorderStability, false);
        BorderStability.BorderBrush = (Brush)FindResource("StatusGreenBorder");

        if (metrics.CapacityK > 0)
        {
            TxtStabilityTitle.Text = $"✓ FINITE CAPACITY STEADY STATE  (K = {metrics.CapacityK}, ρ_eff = {metrics.Rho * 100:F1}%)";
            TxtStabilityDetail.Text = $"Always stable for finite K. Blocking probability P_K = {metrics.BlockingProbability * 100:F2}%, effective arrival rate λ_eff = {metrics.EffectiveLambda:F4} /{unit}.";
            PanelFiniteCapResults.Visibility = Visibility.Visible;
            MetricPk.Text = $"{metrics.BlockingProbability * 100:F2}%";
            MetricLambdaEff.Text = $"{metrics.EffectiveLambda:F4}";
            MetricLambdaEffUnit.Text = $"vehicles / {unit} admitted = λ(1 − P_K)";
        }
        else if (metrics.IsInfiniteServer)
        {
            TxtStabilityTitle.Text = $"✓ INFINITE-SERVER STEADY STATE  (Mean busy servers L = {metrics.L:F2})";
            TxtStabilityDetail.Text = "Every arriving vehicle enters service immediately with zero queue wait (Wq = 0, Lq = 0).";
        }
        else
        {
            TxtStabilityTitle.Text = $"✓ SYSTEM STABLE  (ρ = {metrics.Rho * 100:F1}% < 1.0)";
            TxtStabilityDetail.Text = $"Operating with steady-state equilibrium. Off-load capacity: {(1.0 - metrics.Rho) * 100:F1}%.";
        }

        TxtDerivedRho.Text = metrics.IsInfiniteServer ? "0.0% (∞)" : $"{metrics.Rho * 100:F1}%";

        MetricLambda.Text = $"{metrics.Lambda:F4}";
        MetricLambdaUnit.Text = $"vehicles / {unit}";
        MetricMu.Text = $"{metrics.Mu:F4}";
        MetricMuUnit.Text = $"vehicles / {unit}";
        MetricA.Text = $"{metrics.TrafficIntensity:F4}";
        MetricRho.Text = metrics.IsInfiniteServer ? "0.0%" : $"{metrics.Rho * 100:F1}%";
        MetricP0.Text = $"{metrics.P0 * 100:F1}%";
        MetricPw.Text = $"{metrics.Pwait * 100:F1}%";
        MetricLq.Text = $"{metrics.Lq:F4}";
        MetricWq.Text = $"{metrics.Wq:F4}";
        MetricWqUnit.Text = $"{unit} in queue";
        MetricL.Text = $"{metrics.L:F4}";
        MetricW.Text = $"{metrics.W:F4}";
        MetricWUnit.Text = $"{unit} total time";

        if (prioMetrics != null)
        {
            BorderCalcPriorityResults.Visibility = Visibility.Visible;
            GridCalcPriorityResults.ItemsSource = prioMetrics.Classes;
            TxtCalcPrioritySummary.Text = $"Mean residual service W₀ = {prioMetrics.MeanResidualServiceW0:F4} {unit} · Overall weighted Wq = {metrics.Wq:F4} {unit}, W = {metrics.W:F4} {unit} (Kleinrock conservation holds).";
        }

        string serversDesc = metrics.IsInfiniteServer ? "∞" : metrics.S.ToString();
        string capDesc = metrics.CapacityK > 0 ? $"  |  K = {metrics.CapacityK}" : string.Empty;
        TxtFormulaBreakdown.Text = metrics.FormulaUsed;
        TxtFormulaDetails.Text = $"Model: {metrics.ModelName}  |  Ca = {metrics.Ca:F3}  |  Cs = {metrics.Cs:F3}  |  Servers = {serversDesc}{capDesc}";

        // State Probabilities
        TxtPnUnavailable.Visibility = metrics.HasExactStateProbabilities ? Visibility.Collapsed : Visibility.Visible;
        if (!metrics.HasExactStateProbabilities)
        {
            GridStateProbabilities.ItemsSource = null;
            return;
        }

        int maxN = metrics.CapacityK > 0 ? Math.Min(metrics.CapacityK, 25)
                 : metrics.IsInfiniteServer ? 15
                 : 10;

        var probRows = new List<StateProbabilityRow>();
        double cum = 0;
        for (int n = 0; n <= maxN; n++)
        {
            double pn = metrics.Pn(n);
            cum += pn;
            probRows.Add(new StateProbabilityRow
            {
                N = n,
                PnStr = pn.ToString("F4"),
                PctStr = $"{(pn * 100):F2}%",
                CumStr = $"{(cum * 100):F2}%"
            });
        }
        GridStateProbabilities.ItemsSource = probRows;
    }

    /// <summary>Mean and variance of Uniform[a, b] from the two bound boxes, with an error if the bounds are invalid.</summary>
    private static (double Mean, double Variance, string? Error) UniformMoments(
        string minText, string maxText, double defaultMin, double defaultMax, string what)
    {
        double a = double.TryParse(minText, out double pa) ? pa : defaultMin;
        double b = double.TryParse(maxText, out double pb) ? pb : defaultMax;
        if (a < 0 || b <= a)
            return ((defaultMin + defaultMax) / 2.0, Math.Pow(defaultMax - defaultMin, 2) / 12.0,
                    $"Uniform {what} bounds need 0 ≤ a < b (got a = {a}, b = {b}).");
        return ((a + b) / 2.0, (b - a) * (b - a) / 12.0, null);
    }

    /// <summary>Writes a derived value into a read-only box without re-triggering Recalculate.</summary>
    private void ShowDerivedValue(TextBox box, double value)
    {
        string text = value.ToString("0.####");
        if (box.Text == text) return;
        _syncingInputs = true;
        try { box.Text = text; }
        finally { _syncingInputs = false; }
    }

    private void UpdateHints(bool arrUniform, bool svcUniform)
    {
        bool arrMean = RbArrivalMean.IsChecked == true;
        TxtArrivalHint.Text = arrUniform
            ? "Derived from Uniform bounds: mean = (a + b) / 2 (edit a and b below)"
            : arrMean ? "λ = 1 ÷ this value (Mean headway between vehicle arrivals)" : "Used directly as arrival rate λ";

        bool svcMean = RbServiceMean.IsChecked == true;
        TxtServiceHint.Text = svcUniform
            ? "Derived from Uniform bounds: mean = (a + b) / 2 (edit a and b below)"
            : svcMean ? "μ = 1 ÷ this value (Mean duration to fuel one vehicle)" : "Used directly as service rate μ";
    }
}
