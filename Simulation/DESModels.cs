using System.Collections.Generic;

namespace FuelQ.Simulation;

public enum TimeUnitType { Seconds, Minutes, Hours }
public enum DistType { Exponential, Uniform, Normal, Gamma, Deterministic }

public enum SimulationMode
{
    Continuous,
    StochasticCpTable
}

public enum QueueDiscipline
{
    FCFS,
    PriorityNonPreemptive,
    PriorityPreemptiveResume
}

public record DistConfig(
    DistType Type,
    double Param1 = 0, // Mean, or Min, or Shape (k), or Constant D
    double Param2 = 0  // StdDev, or Max, or Scale (theta)
);

public record PriorityClassConfig(
    int Priority,       // 1 = highest, 2 = medium, 3 = lowest
    string Name,        // e.g., "Emergency / Ambulance", "Fleet / VIP", "Regular"
    double Probability  // share in (0, 1], normalized to sum to 1.0
);

public record DESSimConfig(
    int NumServers,
    TimeUnitType TimeUnit,
    int CustomerLimit,
    double DurationLimit,
    int RandomSeed,
    DistConfig ArrivalDist,
    DistConfig ServiceDist,
    QueueDiscipline Discipline = QueueDiscipline.FCFS,
    List<PriorityClassConfig>? PriorityClasses = null,
    int MaxQueueCapacity = 0, // 0 = infinite; >0 = max system capacity K (servers + waiting buffer)
    SimulationMode Mode = SimulationMode.Continuous,
    double PoissonLambda = 2.89,
    bool RoundServiceTimes = false
)
{
    public static List<PriorityClassConfig> DefaultPriorityClasses =>
    [
        new(1, "Emergency / Ambulance", 0.15),
        new(2, "Fleet / VIP", 0.25),
        new(3, "Regular", 0.60)
    ];
}

public class PoissonCpRow
{
    public int X { get; set; }
    public double Probability { get; set; }
    public double CumulativeProbability { get; set; }
    public double CpLookup { get; set; }
    public string RangeDisplay => $"{CpLookup:F4} – {CumulativeProbability:F4}";
}

public class CustomerEventRow
{
    public int CustomerNumber { get; set; }
    public double ArrivalRandom { get; set; }
    public double InterarrivalTime { get; set; }
    public double ArrivalTime { get; set; }
    public double ServiceRandom { get; set; }
    public double ServiceTime { get; set; }
    public double PriorityRandom { get; set; }
    public int Priority { get; set; } = 1;
    public string PriorityLabel { get; set; } = "—";
    public int PreemptedCount { get; set; }
    public string PreemptedDisplay => PreemptedCount > 0 ? $"Yes ({PreemptedCount})" : "—";
    public double TimeServiceBegins { get; set; }
    public double TimeServiceEnds { get; set; }
    public double WaitingTime { get; set; }      // Wq
    public double TimeInSystem { get; set; }     // W
    public int QueueLengthOnArrival { get; set; }
    public int AssignedServer { get; set; }
    public double IdleTimeOfServer { get; set; }
}

public class PriorityKpiRow
{
    public int Priority { get; set; }
    public string ClassName { get; set; } = string.Empty;
    public int Count { get; set; }
    public double SharePct { get; set; }
    public double AvgWq { get; set; }
    public double AvgW { get; set; }
    public double MaxWq { get; set; }
    public int PreemptedCount { get; set; }
}

public class HourlySummaryRow
{
    public string HourPeriod { get; set; } = string.Empty;
    public int Arrivals { get; set; }
    public int Departures { get; set; }
    public double AvgWait { get; set; }
    public double AvgQueueLength { get; set; }
    public double PeakQueueLength { get; set; }
    public double ServerUtilization { get; set; }
}

public class TheoreticalComparisonRow
{
    public string MetricName { get; set; } = string.Empty;
    public string Symbol { get; set; } = string.Empty;
    public string SimulatedValue { get; set; } = string.Empty;
    public string TheoreticalValue { get; set; } = string.Empty;
    public string ErrorDelta { get; set; } = string.Empty;
}

public record DESSimulationResult(
    List<CustomerEventRow> CustomerRows,
    List<HourlySummaryRow> HourlyRows,
    List<TheoreticalComparisonRow> ComparisonRows,
    List<(double Time, int QLen)> QueueTimeline,
    List<(double WaitBin, int Count, double Pct)> WaitDistribution,
    double AvgInterarrivalTime,
    double AvgServiceTime,
    double AvgWaitingTime,
    double AvgSystemTime,
    double AvgQueueLength,
    double AvgSystemLength,
    int MaxQueueLength,
    double MaxWaitingTime,
    double ServerUtilization,
    double Throughput,
    int TotalCustomersServed,
    double TotalSimTime,
    string TimeUnitStr,
    bool StoppedByDurationCap = false, // run ended at the duration cap before reaching CustomerLimit
    int CustomerLimit = 0,
    int BalkedCount = 0,
    List<PriorityKpiRow>? PriorityKpis = null,
    QueueDiscipline Discipline = QueueDiscipline.FCFS,
    SimulationMode Mode = SimulationMode.Continuous,
    List<PoissonCpRow>? PoissonCpTable = null
);
