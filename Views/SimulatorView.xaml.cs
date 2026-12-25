using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FuelQ.Simulation;

namespace FuelQ.Views;

public partial class SimulatorView : UserControl
{
    private bool _loaded;
    private bool _isRunning;
    private const int MaxCustomerLimit = GeneralDESimulator.SafetyMaxCustomers;

    public SimulatorView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (!_loaded)
            {
                _loaded = true;
                UpdatePrioritySumBadge();
                RunSimulation();
            }
        };
    }

    private void SimArrDist_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded) return;
        int idx = CbSimArrDist.SelectedIndex;
        PanelSimArrExp.Visibility     = idx == 0 ? Visibility.Visible : Visibility.Collapsed;
        PanelSimArrUniform.Visibility = idx == 1 ? Visibility.Visible : Visibility.Collapsed;
        PanelSimArrNormal.Visibility  = idx == 2 ? Visibility.Visible : Visibility.Collapsed;
        PanelSimArrGamma.Visibility   = idx == 3 ? Visibility.Visible : Visibility.Collapsed;
        PanelSimArrDet.Visibility     = idx == 4 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SimSvcDist_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded) return;
        int idx = CbSimSvcDist.SelectedIndex;
        PanelSimSvcExp.Visibility     = idx == 0 ? Visibility.Visible : Visibility.Collapsed;
        PanelSimSvcNormal.Visibility  = idx == 1 ? Visibility.Visible : Visibility.Collapsed;
        PanelSimSvcGamma.Visibility   = idx == 2 ? Visibility.Visible : Visibility.Collapsed;
        PanelSimSvcUniform.Visibility = idx == 3 ? Visibility.Visible : Visibility.Collapsed;
        PanelSimSvcDet.Visibility     = idx == 4 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void QueueDiscipline_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loaded) return;
        PanelPriorityConfig.Visibility = CbQueueDiscipline.SelectedIndex > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        UpdatePrioritySumBadge();
    }

    private void PrioClassCount_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        bool three = RbPrio3Classes.IsChecked == true;
        RowPrio3.Visibility = three ? Visibility.Visible : Visibility.Collapsed;
        if (!three)
        {
            // Adjust 2-class defaults cleanly if user still had 15/25/60
            if (TbPrio1Prob.Text == "15" && TbPrio2Prob.Text == "25")
            {
                TbPrio1Prob.Text = "25";
                TbPrio2Prob.Text = "75";
                TbPrio2Name.Text = "Regular";
            }
        }
        else
        {
            if (TbPrio1Prob.Text == "25" && TbPrio2Prob.Text == "75" && TbPrio2Name.Text == "Regular")
            {
                TbPrio1Prob.Text = "15";
                TbPrio2Prob.Text = "25";
                TbPrio2Name.Text = "Fleet / VIP";
                TbPrio3Prob.Text = "60";
            }
        }
        UpdatePrioritySumBadge();
    }

    private void PrioProb_Changed(object sender, TextChangedEventArgs e)
    {
        if (!_loaded) return;
        UpdatePrioritySumBadge();
    }

    private void UpdatePrioritySumBadge()
    {
        double sum = GetPriorityProbSum();
        TxtPrioProbSum.Text = $"Sum: {sum:F1}%";
        bool ok = Math.Abs(sum - 100.0) < 0.05;
        TxtPrioProbSum.Foreground = ok
            ? (Brush)FindResource("StatusGreenText")
            : (Brush)FindResource("AccentOrange");
    }

    private double GetPriorityProbSum()
    {
        double p1 = double.TryParse(TbPrio1Prob.Text, out double v1) ? Math.Max(0, v1) : 0;
        double p2 = double.TryParse(TbPrio2Prob.Text, out double v2) ? Math.Max(0, v2) : 0;
        double p3 = RbPrio3Classes.IsChecked == true && double.TryParse(TbPrio3Prob.Text, out double v3) ? Math.Max(0, v3) : 0;
        return p1 + p2 + p3;
    }

    private void RunSim_Click(object sender, RoutedEventArgs e)
    {
        RunSimulation();
    }

    private void ResetSim_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning) return;
        TbSimServers.Text = "2";
        CbSimTimeUnit.SelectedIndex = 0; // Minutes
        TbSimCustomerLimit.Text = "0";
        TbSimDurationCap.Text = "480";
        TbSimSeed.Text = "";
        TbSimReplications.Text = "10";
        TbSimCapacityK.Text = "0";

        CbSimArrDist.SelectedIndex = 0;
        TbSimArrExpMean.Text = "3.0";
        TbSimArrUniMin.Text = "2.0";
        TbSimArrUniMax.Text = "4.0";
        TbSimArrNormMean.Text = "3.0";
        TbSimArrNormStd.Text = "1.0";
        TbSimArrGammaShape.Text = "2.0";
        TbSimArrGammaScale.Text = "1.5";
        TbSimArrDetVal.Text = "3.0";

        CbSimSvcDist.SelectedIndex = 0;
        TbSimSvcExpMean.Text = "2.0";
        TbSimSvcNormMean.Text = "2.0";
        TbSimSvcNormStd.Text = "0.8";
        TbSimSvcGammaShape.Text = "2.0";
        TbSimSvcGammaScale.Text = "1.0";
        TbSimSvcUniMin.Text = "1.0";
        TbSimSvcUniMax.Text = "3.0";
        TbSimSvcDetVal.Text = "2.0";

        CbQueueDiscipline.SelectedIndex = 0;
        RbPrio3Classes.IsChecked = true;
        TbPrio1Name.Text = "Emergency / Ambulance";
        TbPrio1Prob.Text = "15";
        TbPrio2Name.Text = "Fleet / VIP";
        TbPrio2Prob.Text = "25";
        TbPrio3Name.Text = "Regular";
        TbPrio3Prob.Text = "60";
        RowPrio3.Visibility = Visibility.Visible;
        PanelPriorityConfig.Visibility = Visibility.Collapsed;

        // Reset arrival panel visibility (index 0 = Exponential)
        PanelSimArrExp.Visibility     = Visibility.Visible;
        PanelSimArrUniform.Visibility = Visibility.Collapsed;
        PanelSimArrNormal.Visibility  = Visibility.Collapsed;
        PanelSimArrGamma.Visibility   = Visibility.Collapsed;
        PanelSimArrDet.Visibility     = Visibility.Collapsed;

        // Reset service panel visibility (index 0 = Exponential)
        PanelSimSvcExp.Visibility     = Visibility.Visible;
        PanelSimSvcNormal.Visibility  = Visibility.Collapsed;
        PanelSimSvcGamma.Visibility   = Visibility.Collapsed;
        PanelSimSvcUniform.Visibility = Visibility.Collapsed;
        PanelSimSvcDet.Visibility     = Visibility.Collapsed;

        UpdatePrioritySumBadge();
        RunSimulation();
    }

    private async void RunSimulation()
    {
        if (_isRunning) return;
        _isRunning = true;
        BtnRunSim.IsEnabled = false;
        BtnResetSim.IsEnabled = false;
        BtnRunSim.Content = "⏳ Simulating...";

        try
        {
            var (cfg, replications, seedWasTyped) = BuildConfig();
            var (summary, xs, ys, waitVals, waitLabels) = await Task.Run(() =>
            {
                var rep = DESReplicationRunner.Run(cfg, replications);
                var r = rep.FirstRun;
                int tlCount = r.QueueTimeline.Count;
                var xArr = new double[tlCount];
                var yArr = new double[tlCount];
                for (int i = 0; i < tlCount; i++)
                {
                    xArr[i] = r.QueueTimeline[i].Time;
                    yArr[i] = r.QueueTimeline[i].QLen;
                }

                int wdCount = r.WaitDistribution.Count;
                var vArr = new double[wdCount];
                var lArr = new string[wdCount];
                for (int i = 0; i < wdCount; i++)
                {
                    vArr[i] = r.WaitDistribution[i].Pct;
                    lArr[i] = $"≤{r.WaitDistribution[i].WaitBin:F1}{r.TimeUnitStr}";
                }

                return (rep, xArr, yArr, vArr, lArr);
            });
            DisplaySimulationResult(summary.FirstRun, xs, ys, waitVals, waitLabels);
            DisplayReplications(summary, cfg, seedWasTyped);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Simulation error: {ex.Message}", "DES Engine", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _isRunning = false;
            BtnRunSim.IsEnabled = true;
            BtnResetSim.IsEnabled = true;
            BtnRunSim.Content = "▶  Run Discrete Event Simulation";
        }
    }

    private (DESSimConfig Config, int Replications, bool SeedWasTyped) BuildConfig()
    {
        int servers = int.TryParse(TbSimServers.Text, out int s) ? Math.Clamp(s, 1, 50) : 2;
        // 0 = no fixed N: the run stops at time T and the number of customers is a random output
        int limit = int.TryParse(TbSimCustomerLimit.Text, out int n) ? Math.Clamp(n, 0, MaxCustomerLimit) : 0;
        if (TbSimCustomerLimit.Text != limit.ToString()) TbSimCustomerLimit.Text = limit.ToString();
        double duration = double.TryParse(TbSimDurationCap.Text, out double d) && d > 0 ? d : 480.0;
        if (TbSimDurationCap.Text != duration.ToString()) TbSimDurationCap.Text = duration.ToString();
        // Blank seed = a fresh random stream every run; a typed seed reproduces a run exactly
        bool seedWasTyped = int.TryParse(TbSimSeed.Text, out int sd);
        int seed = seedWasTyped ? sd : Random.Shared.Next(1, 1_000_000);
        int replications = int.TryParse(TbSimReplications.Text, out int rp)
            ? Math.Clamp(rp, 1, DESReplicationRunner.MaxReplications) : 10;
        if (TbSimReplications.Text != replications.ToString()) TbSimReplications.Text = replications.ToString();
        int capacityK = int.TryParse(TbSimCapacityK.Text, out int cap) ? Math.Max(0, cap) : 0;

        var unit = CbSimTimeUnit.SelectedIndex switch
        {
            1 => TimeUnitType.Seconds,
            2 => TimeUnitType.Hours,
            _ => TimeUnitType.Minutes
        };

        // Build Arrival Distribution
        DistConfig arrConfig;
        switch (CbSimArrDist.SelectedIndex)
        {
            case 1: // Uniform
                double uMin = double.TryParse(TbSimArrUniMin.Text, out double a1) ? a1 : 2.0;
                double uMax = double.TryParse(TbSimArrUniMax.Text, out double a2) ? a2 : 4.0;
                arrConfig = new DistConfig(DistType.Uniform, uMin, uMax);
                break;
            case 2: // Normal
                double nMean = double.TryParse(TbSimArrNormMean.Text, out double nm) ? nm : 3.0;
                double nStd = double.TryParse(TbSimArrNormStd.Text, out double ns) ? ns : 1.0;
                arrConfig = new DistConfig(DistType.Normal, nMean, nStd);
                break;
            case 3: // Gamma (Erlang-k)
                double agShape = double.TryParse(TbSimArrGammaShape.Text, out double ags) ? ags : 2.0;
                double agScale = double.TryParse(TbSimArrGammaScale.Text, out double agsc) ? agsc : 1.5;
                arrConfig = new DistConfig(DistType.Gamma, agShape, agScale);
                break;
            case 4: // Deterministic
                double aDet = double.TryParse(TbSimArrDetVal.Text, out double adv) ? adv : 3.0;
                arrConfig = new DistConfig(DistType.Deterministic, aDet);
                break;
            default: // Exponential
                double expMean = double.TryParse(TbSimArrExpMean.Text, out double em) ? em : 3.0;
                arrConfig = new DistConfig(DistType.Exponential, expMean);
                break;
        }

        // Build Service Distribution
        DistConfig svcConfig;
        switch (CbSimSvcDist.SelectedIndex)
        {
            case 1: // Normal
                double sMean = double.TryParse(TbSimSvcNormMean.Text, out double sm) ? sm : 2.0;
                double sStd = double.TryParse(TbSimSvcNormStd.Text, out double ss) ? ss : 0.8;
                svcConfig = new DistConfig(DistType.Normal, sMean, sStd);
                break;
            case 2: // Gamma
                double gShape = double.TryParse(TbSimSvcGammaShape.Text, out double gs) ? gs : 2.0;
                double gScale = double.TryParse(TbSimSvcGammaScale.Text, out double gsc) ? gsc : 1.0;
                svcConfig = new DistConfig(DistType.Gamma, gShape, gScale);
                break;
            case 3: // Uniform
                double sMin = double.TryParse(TbSimSvcUniMin.Text, out double su1) ? su1 : 1.0;
                double sMax = double.TryParse(TbSimSvcUniMax.Text, out double su2) ? su2 : 3.0;
                svcConfig = new DistConfig(DistType.Uniform, sMin, sMax);
                break;
            case 4: // Deterministic
                double sDet = double.TryParse(TbSimSvcDetVal.Text, out double sdv) ? sdv : 2.0;
                svcConfig = new DistConfig(DistType.Deterministic, sDet);
                break;
            default: // Exponential
                double sExpMean = double.TryParse(TbSimSvcExpMean.Text, out double sem) ? sem : 2.0;
                svcConfig = new DistConfig(DistType.Exponential, sExpMean);
                break;
        }

        var discipline = CbQueueDiscipline.SelectedIndex switch
        {
            1 => QueueDiscipline.PriorityNonPreemptive,
            2 => QueueDiscipline.PriorityPreemptiveResume,
            _ => QueueDiscipline.FCFS
        };

        List<PriorityClassConfig>? prioClasses = null;
        if (discipline != QueueDiscipline.FCFS)
        {
            double p1 = double.TryParse(TbPrio1Prob.Text, out double v1) ? Math.Max(0, v1) : 15;
            double p2 = double.TryParse(TbPrio2Prob.Text, out double v2) ? Math.Max(0, v2) : 25;
            prioClasses =
            [
                new(1, string.IsNullOrWhiteSpace(TbPrio1Name.Text) ? "Emergency / Ambulance" : TbPrio1Name.Text.Trim(), p1),
                new(2, string.IsNullOrWhiteSpace(TbPrio2Name.Text) ? "Fleet / VIP" : TbPrio2Name.Text.Trim(), p2)
            ];
            if (RbPrio3Classes.IsChecked == true)
            {
                double p3 = double.TryParse(TbPrio3Prob.Text, out double v3) ? Math.Max(0, v3) : 60;
                prioClasses.Add(new(3, string.IsNullOrWhiteSpace(TbPrio3Name.Text) ? "Regular" : TbPrio3Name.Text.Trim(), p3));
            }
        }

        var cfg = new DESSimConfig(servers, unit, limit, duration, seed, arrConfig, svcConfig, discipline, prioClasses, capacityK);
        return (cfg, replications, seedWasTyped);
    }

    private void DisplayReplications(ReplicationSummary rep, DESSimConfig cfg, bool seedWasTyped)
    {
        string u = rep.FirstRun.TimeUnitStr;
        var n = rep.Stats[0];   // N(T): vehicles arriving in T
        int reps = rep.Rows.Count;
        int lastSeed = rep.Rows[^1].Seed;

        TxtSimSeedUsed.Text = seedWasTyped
            ? $"Seed {cfg.RandomSeed} typed: runs use seeds {cfg.RandomSeed}–{lastSeed} (repeatable)."
            : $"This run used seeds {cfg.RandomSeed}–{lastSeed}. Type {cfg.RandomSeed} here to repeat it exactly.";

        if (rep.IsTimeBased)
        {
            TxtRepSummary.Text =
                $"Each replication simulates T = {cfg.DurationLimit:G} {u}. The number of vehicles that arrive is a random " +
                $"variable N(T): across {reps} replication(s) it ranged from {n.Min:N0} to {n.Max:N0} " +
                $"(mean {n.Mean:F1}, std dev {n.StdDev:F1}, 95% CI {n.Mean:F1} ± {n.CiHalfWidth:F1}). " +
                $"Theory: E[N(T)] = λT = {rep.ExpectedArrivals:F1} with σ ≈ {rep.ExpectedArrivalsStdDev:F1}" +
                (cfg.ArrivalDist.Type == DistType.Exponential ? " (Poisson: Var = λT)." : ".") +
                " Press Run again for new random numbers and a different count.";
        }
        else
        {
            TxtRepSummary.Text = cfg.CustomerLimit > 0
                ? $"Fixed-N mode: every replication was stopped at exactly N = {cfg.CustomerLimit:N0} vehicles, so the number " +
                  "of customers is an input here, not a random output. Set FIXED CUSTOMERS (N) to 0 to stop at time T " +
                  "and let the count vary."
                : $"At least one replication hit the safety limit of {GeneralDESimulator.SafetyMaxCustomers:N0} vehicles before " +
                  $"T = {cfg.DurationLimit:G} {u}. Lower T so the run is ended by time and the count stays random.";
        }

        GridRepStats.ItemsSource = rep.Stats;
        GridRepRows.ItemsSource = rep.Rows;
        TxtRepDetailNote.Text =
            $"The KPI tiles, comparison table, charts and event tables below show replication 1 (seed {rep.Rows[0].Seed}). " +
            "A single finite run differs from steady-state theory by chance; use the replication means and confidence intervals above for conclusions.";
    }

    private void DisplaySimulationResult(DESSimulationResult res, double[] xs, double[] ys, double[] waitVals, string[] waitLabels)
    {
        string u = res.TimeUnitStr;
        bool isPriority = res.Discipline != QueueDiscipline.FCFS;

        // Stopping at time T is the normal (stochastic) mode; warn only when a fixed vehicle count ended the run
        bool stoppedByCount = !res.StoppedByDurationCap && res.TotalCustomersServed + res.BalkedCount >= res.CustomerLimit;
        TxtSimCapWarning.Visibility = stoppedByCount ? Visibility.Visible : Visibility.Collapsed;
        TxtSimCapWarning.Text = stoppedByCount
            ? $"⚠ This run was stopped by a vehicle count ({res.CustomerLimit:N0}), not by the simulation time T, " +
              "so the number of customers did not come out of the random process."
            : string.Empty;

        // KPI Badges
        SimMetricAvgWq.Text = res.AvgWaitingTime.ToString("F2");
        SimMetricAvgWqUnit.Text = $"{u} in queue";
        SimMetricMaxWq.Text = res.MaxWaitingTime.ToString("F2");
        SimMetricMaxWqUnit.Text = $"{u} peak delay";
        SimMetricAvgLq.Text = res.AvgQueueLength.ToString("F2");
        SimMetricMaxQLen.Text = res.MaxQueueLength.ToString();
        SimMetricRho.Text = $"{(res.ServerUtilization * 100):F1}%";

        int totalArr = res.TotalCustomersServed + res.BalkedCount;
        double balkPct = totalArr > 0 ? (double)res.BalkedCount / totalArr * 100.0 : 0.0;
        SimMetricBalked.Text = res.BalkedCount.ToString("N0");
        SimMetricBalkedSub.Text = $"{balkPct:F2}% blocked";

        SimMetricAvgW.Text = res.AvgSystemTime.ToString("F2");
        SimMetricAvgWUnit.Text = $"{u} total turnaround";
        SimMetricAvgL.Text = res.AvgSystemLength.ToString("F2");
        SimMetricThroughput.Text = res.Throughput.ToString("F3");
        SimMetricThroughputUnit.Text = $"vehicles / {u}";
        SimMetricTotalServed.Text = res.TotalCustomersServed.ToString("N0");
        SimMetricTotalTime.Text = res.TotalSimTime.ToString("F1");
        SimMetricTotalTimeUnit.Text = $"{u} total elapsed";

        int totalPreemptions = res.PriorityKpis?.Sum(p => p.PreemptedCount) ?? 0;
        SimMetricPreemptions.Text = totalPreemptions.ToString("N0");
        SimMetricDisciplineSub.Text = res.Discipline switch
        {
            QueueDiscipline.PriorityNonPreemptive => "Non-preemptive priority",
            QueueDiscipline.PriorityPreemptiveResume => "Preemptive-resume",
            _ => "FCFS mode"
        };

        // Per-Priority KPI Summary Table
        BorderPriorityKpis.Visibility = isPriority && res.PriorityKpis != null
            ? Visibility.Visible
            : Visibility.Collapsed;
        GridPriorityKpis.ItemsSource = res.PriorityKpis;
        if (isPriority)
        {
            TxtPrioritySummarySubtitle.Text = res.Discipline == QueueDiscipline.PriorityPreemptiveResume
                ? $"Preemptive-Resume breakdown ({u}): higher-priority arrivals interrupt lower-priority service and resume remaining work later."
                : $"Non-Preemptive (Head-of-Line) breakdown ({u}): waiting queue ordered by (Priority, ArrivalTime), FCFS within each class.";
        }

        // Toggle Priority columns in Random & Event DataGrids
        var prioColVis = isPriority ? Visibility.Visible : Visibility.Collapsed;
        ColRandPrio.Visibility = prioColVis;
        ColRandPrioLabel.Visibility = prioColVis;
        ColEventPriority.Visibility = prioColVis;
        ColEventPreempted.Visibility = prioColVis;

        // Comparison Table
        GridComparison.ItemsSource = res.ComparisonRows;

        // Random Numbers Table
        GridRandomNumbers.ItemsSource = res.CustomerRows;

        // Event-by-Event Simulation Table
        GridEventTable.ItemsSource = res.CustomerRows;

        // Hourly Summary Table
        GridHourly.ItemsSource = res.HourlyRows;

        // Charts
        if (xs.Length > 0)
        {
            ChartTimeline.XAxisLabel = $"Time ({u})";
            ChartTimeline.YAxisLabel = "Queue Length (veh)";
            ChartTimeline.SetSeries([(xs, ys, Color.FromRgb(0xFF, 0xB0, 0x20), "Q(t)")]);
        }

        if (waitVals.Length > 0)
        {
            ChartWaitDist.XAxisLabel = $"Wait Time Interval ({u})";
            ChartWaitDist.YAxisLabel = "% of Vehicles";
            ChartWaitDist.Labels = waitLabels;
            ChartWaitDist.Values = waitVals;
        }
    }

    private void NestedGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not DependencyObject grid) return;
        var innerScroller = FindVisualChild<ScrollViewer>(grid);
        bool atTop = innerScroller == null || innerScroller.ScrollableHeight <= 0 || innerScroller.VerticalOffset <= 0;
        bool atBottom = innerScroller == null || innerScroller.ScrollableHeight <= 0 || innerScroller.VerticalOffset >= innerScroller.ScrollableHeight;

        if ((e.Delta > 0 && atTop) || (e.Delta < 0 && atBottom))
        {
            e.Handled = true;
            PageScroller.ScrollToVerticalOffset(PageScroller.VerticalOffset - e.Delta * 0.6);
        }
    }

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) return match;
            var nested = FindVisualChild<T>(child);
            if (nested != null) return nested;
        }
        return null;
    }
}
