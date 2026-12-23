using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using FuelQ.Statistics;

namespace FuelQ.Views;

public partial class EmpiricalDataView : UserControl
{
    private List<ForecourtObservationRecord> _allRecords = [];
    private List<ForecourtObservationRecord> _records = [];
    private string _sourceLabel = string.Empty;
    private bool _initialLoaded;

    public EmpiricalDataView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (!_initialLoaded)
            {
                _initialLoaded = true;
                LoadEmbeddedFieldData();
            }
        };
    }

    private void LoadFieldData_Click(object sender, RoutedEventArgs e)
    {
        LoadEmbeddedFieldData();
    }

    private void LoadEmbeddedFieldData()
    {
        _allRecords = DatasetIngestionEngine.LoadEmbeddedFieldDataset();
        _sourceLabel = "Group G Field Data";
        CbTimeWindow.SelectedIndex = 0;

        if (_allRecords.Count > 0)
        {
            ApplyTimeWindowFilter($"● {_allRecords.Count} Group G field observations loaded");
            StatusSession.Text = "Group G field data · Morning / Afternoon / Evening Peak / Night";
            ExecuteChiSquare();
        }
        else
        {
            StatusRecords.Text = "No embedded field data found. Load a CSV or generate the synthetic baseline.";
        }
    }

    private void GenerateBaseline_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _allRecords = DatasetIngestionEngine.GenerateAndSave();
            _sourceLabel = "synthetic baseline";
        }
        catch (Exception ex)
        {
            _allRecords = DatasetIngestionEngine.Generate();
            _sourceLabel = $"synthetic baseline (could not write CSV: {ex.Message})";
        }

        CbTimeWindow.SelectedIndex = 0;
        ApplyTimeWindowFilter($"● {_allRecords.Count} synthetic records generated & saved");
        StatusSession.Text = "Synthetic baseline (seed 2026), not field data";
        if (_records.Count >= 10) ExecuteChiSquare();
    }

    private void BrowseCsv_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "CSV Files (*.csv)|*.csv|All Files (*.*)|*.*",
            Title  = "Load Forecourt Observation CSV"
        };
        if (dlg.ShowDialog() != true) return;

        int skippedRows = 0;
        try
        {
            _allRecords = DatasetIngestionEngine.LoadFromCsv(dlg.FileName, out skippedRows);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not read CSV file:\n{ex.Message}", "Load CSV",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string fileName = System.IO.Path.GetFileName(dlg.FileName);
        _sourceLabel = fileName;
        CbTimeWindow.SelectedIndex = 0;

        string statusMsg;
        if (_allRecords.Count > 0)
        {
            statusMsg = skippedRows > 0
                ? $"● {_allRecords.Count} records loaded from {fileName} (⚠ {skippedRows} malformed row(s) skipped)"
                : $"● {_allRecords.Count} records loaded from {fileName}";
        }
        else
        {
            statusMsg = $"⚠ 0 valid records found in {fileName} (need numeric IAT / ServiceDuration or ArrivalTime columns)";
        }

        ApplyTimeWindowFilter(statusMsg);
        StatusSession.Text = _allRecords.Count > 0 ? "Loaded from CSV" : "No valid rows loaded";
        if (_records.Count >= 10) ExecuteChiSquare();
    }

    private void TimeWindow_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _allRecords.Count == 0) return;
        ApplyTimeWindowFilter(null);
        if (_records.Count >= 10) ExecuteChiSquare();
    }

    private void ApplyTimeWindowFilter(string? overrideStatus)
    {
        int idx = CbTimeWindow?.SelectedIndex ?? 0;
        _records = idx switch
        {
            1 => DatasetIngestionEngine.FilterByTimeWindow(_allRecords, 6, 12),
            2 => DatasetIngestionEngine.FilterByTimeWindow(_allRecords, 12, 17),
            3 => DatasetIngestionEngine.FilterByTimeWindow(_allRecords, 17, 20),
            4 => DatasetIngestionEngine.FilterByTimeWindow(_allRecords, 20, 6),
            _ => [.. _allRecords]
        };

        if (overrideStatus != null)
        {
            StatusRecords.Text = overrideStatus;
        }
        else
        {
            string winName = (CbTimeWindow?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "All Times";
            StatusRecords.Text = idx == 0
                ? $"● {_records.Count} records ({_sourceLabel})"
                : $"● {_records.Count} of {_allRecords.Count} records in {winName}";
        }

        RefreshGrid();
        StatusOutliers.Visibility = Visibility.Collapsed;
        UpdateHistograms();
    }

    private void DetectOutliers_Click(object sender, RoutedEventArgs e)
    {
        if (_records.Count == 0) { StatusRecords.Text = "No data loaded. Generate or load a CSV first."; return; }
        int n = OutlierDetector.Detect(_records);
        RefreshGrid();
        StatusOutliers.Text = $"⚠ {n} service-time outliers flagged ({n * 100.0 / _records.Count:F2}%); χ² still uses all inter-arrivals";
        StatusOutliers.Visibility = Visibility.Visible;
    }

    private void RunChiSquare_Click(object sender, RoutedEventArgs e)
    {
        if (_records.Count < 10) { StatusRecords.Text = "Need at least 10 records to run Chi-Square."; return; }
        ExecuteChiSquare();
    }

    private void ChiConfig_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _records.Count < 10) return;
        ExecuteChiSquare();
    }

    private void ExecuteChiSquare()
    {
        var target = CbChiTarget.SelectedIndex == 1
            ? ChiSquareGoodnessOfFit.TargetMetric.ServiceDuration
            : ChiSquareGoodnessOfFit.TargetMetric.InterArrivalTime;

        var dist = CbChiDist.SelectedIndex switch
        {
            1 => ChiSquareGoodnessOfFit.CandidateDistribution.Normal,
            2 => ChiSquareGoodnessOfFit.CandidateDistribution.Uniform,
            3 => ChiSquareGoodnessOfFit.CandidateDistribution.Gamma,
            4 => ChiSquareGoodnessOfFit.CandidateDistribution.Poisson,
            _ => ChiSquareGoodnessOfFit.CandidateDistribution.Exponential
        };

        var result = ChiSquareGoodnessOfFit.Run(_records, target, dist);
        DisplayChiSquareResult(result);
    }

    private void RefreshGrid()
    {
        ObservationGrid.ItemsSource = null;
        ObservationGrid.ItemsSource = _records;
    }

    private void UpdateHistograms()
    {
        if (_records.Count == 0)
        {
            IatHistogram.Values = null;
            IatHistogram.Labels = null;
            SvcHistogram.Values = null;
            SvcHistogram.Labels = null;
            return;
        }

        const int bins = 12;
        // IAT histogram
        var iats = _records.Select(r => r.InterArrivalTime).ToArray();
        ComputeHistogram(iats, bins, out double[] iatCounts, out string[] iatLabels);
        IatHistogram.Values = iatCounts;
        IatHistogram.Labels = iatLabels;

        // Service duration histogram
        var svcs = _records.Select(r => r.ServiceDuration).ToArray();
        ComputeHistogram(svcs, bins, out double[] svcCounts, out string[] svcLabels);
        SvcHistogram.Values = svcCounts;
        SvcHistogram.Labels = svcLabels;
    }

    private static void ComputeHistogram(double[] data, int bins,
        out double[] counts, out string[] labels)
    {
        counts = new double[bins];
        labels = new string[bins];
        if (data.Length == 0) return;

        double min = data.Min();
        double max = data.Max();
        if (max <= min) max = min + 1;
        double width = (max - min) / bins;

        foreach (double v in data)
        {
            int b = (int)((v - min) / width);
            if (b >= bins) b = bins - 1;
            counts[b]++;
        }
        for (int i = 0; i < bins; i++)
            labels[i] = $"{min + i * width:F0}";
    }

    private void DisplayChiSquareResult(ChiSquareGoodnessOfFit.Result r)
    {
        ChiBins.Text     = r.Bins.ToString();
        ChiBinsHint.Text = r.DistributionLabel == "Poisson" ? "count bins (E ≥ 5)" : "≥ 8 req. met";
        ChiDf.Text       = r.DegreesOfFreedom.ToString();
        ChiDfHint.Text   = $"k - 1 - p(={r.EstimatedParams})";
        ChiStat.Text     = r.ChiSquareStat.ToString("F2");
        ChiCritical.Text = r.CriticalValue.ToString("F2");
        ChiPValue.Text   = r.PValue.ToString("F3");

        ChiStatHint.Text        = r.H0Accepted ? "χ² < Critical ✓" : "χ² ≥ Critical ✗";
        ChiHypothesisLabel.Text = $"H₀ ({r.TargetLabel}): {r.DistributionLabel} ({r.ParameterSummary})";

        ChiPValue.Foreground = r.H0Accepted
            ? (Brush)FindResource("StatusGreenText")
            : (Brush)FindResource("StatusRedText");

        bool accept = r.H0Accepted;
        ChiVerdictBorder.Background  = accept ? (Brush)FindResource("StatusGreenBg")  : (Brush)FindResource("StatusRedBg");
        ChiVerdictBorder.BorderBrush = accept ? (Brush)FindResource("StatusGreenBorder") : (Brush)FindResource("StatusRedBorder");

        ChiVerdict.Foreground = accept ? (Brush)FindResource("StatusGreenText") : (Brush)FindResource("StatusRedText");
        string implication = r.TargetLabel.StartsWith("Service", StringComparison.OrdinalIgnoreCase) && !accept && r.DistributionLabel == "Exponential"
            ? " Use M/G/1, M/G/s, or DES instead of M/M/s."
            : string.Empty;

        ChiVerdict.Text = accept
            ? $"✓ H0 Not Rejected: {r.TargetLabel} are consistent with {r.DistributionLabel}\n" +
              $"At α = 0.05, χ² = {r.ChiSquareStat:F2} < critical {r.CriticalValue:F2} (p = {r.PValue:F3})."
            : $"✗ H0 Rejected: {r.TargetLabel} do not fit {r.DistributionLabel}\n" +
              $"At α = 0.05, χ² = {r.ChiSquareStat:F2} ≥ critical {r.CriticalValue:F2} (p = {r.PValue:F3}).{implication}";
    }
}
