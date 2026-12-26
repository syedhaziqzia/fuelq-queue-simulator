using System;
using System.Collections.Generic;
using System.Linq;
using FuelQ.Distributions;
using FuelQ.Models;

namespace FuelQ.Simulation;

/// <summary>
/// Simulation-table and event-driven DES engine for an s-server queue.
/// - Infinite-capacity FCFS uses the exact multi-server Lindley recursion so every
///   inverse-transform row and hand calculation stays unchanged.
/// - Priority (Non-Preemptive / Preemptive-Resume) and finite-capacity (K) runs use
///   an event-driven engine with inverse-transform priority sampling (R_prio).
/// </summary>
public static class GeneralDESimulator
{
    // Bounds keep inverse transforms finite after rounding R to 4 decimals
    private const double MinR = 0.0001, MaxR = 0.9999;

    public static DESSimulationResult Run(DESSimConfig cfg)
    {
        List<PoissonCpRow>? cpTable = cfg.Mode == SimulationMode.StochasticCpTable
            ? BuildPoissonCpTable(cfg.PoissonLambda)
            : null;

        if (cfg.Discipline != QueueDiscipline.FCFS || cfg.MaxQueueCapacity > 0)
            return RunEventDriven(cfg, cpTable);

        return RunFcfsInfinite(cfg, cpTable);
    }

    /// <summary>
    /// Builds the classroom Poisson Cumulative Probability (CP) lookup table for a given λ,
    /// starting at x = 0 and stopping as soon as CP(x) rounds to 1.0000 (4 decimal places).
    /// The resulting row count determines the post-calculation number of customers N.
    /// </summary>
    public static List<PoissonCpRow> BuildPoissonCpTable(double lambda)
    {
        double lam = lambda > 0 ? lambda : 1.0;
        var rows = new List<PoissonCpRow>();

        double p = Math.Exp(-lam);
        double cp = 0.0;
        double prevCpDisplay = 0.0;

        for (int x = 0; x <= 500; x++)
        {
            if (x > 0)
                p *= lam / x;

            cp += p;
            double cpRounded = Math.Min(1.0, Math.Round(cp, 4, MidpointRounding.AwayFromZero));

            rows.Add(new PoissonCpRow
            {
                X = x,
                Probability = Math.Round(p, 6),
                CumulativeProbability = cpRounded,
                CpLookup = prevCpDisplay
            });

            prevCpDisplay = cpRounded;

            if (cp >= 0.9999 || cpRounded >= 1.0)
                break;
        }

        if (rows.Count > 0)
            rows[^1].CumulativeProbability = 1.0;

        return rows;
    }

    private static int LookupInterarrival(double r, List<PoissonCpRow> cpTable)
    {
        for (int i = 0; i < cpTable.Count; i++)
        {
            if (r <= cpTable[i].CumulativeProbability)
                return cpTable[i].X;
        }
        return cpTable[^1].X;
    }

    /// <summary>
    /// Existing FCFS infinite-capacity code path kept intact for exact reproducibility,
    /// with optional classroom Poisson CP-table arrival mapping.
    /// </summary>
    private static DESSimulationResult RunFcfsInfinite(DESSimConfig cfg, List<PoissonCpRow>? cpTable = null)
    {
        var rng = new Random(cfg.RandomSeed);
        bool isCpMode = cpTable != null && cpTable.Count > 0;
        int numServers = Math.Max(1, cfg.NumServers);
        int maxCustomers = isCpMode ? cpTable!.Count : Math.Max(1, cfg.CustomerLimit);
        double maxDuration = isCpMode ? double.MaxValue : (cfg.DurationLimit > 0 ? cfg.DurationLimit : double.MaxValue);

        string timeUnitStr = FormatTimeUnit(cfg.TimeUnit);

        // Server states: when each server is free next
        double[] serverFreeAt = new double[numServers];
        double[] serverBusyDuration = new double[numServers];

        var customerRows = new List<CustomerEventRow>(Math.Min(maxCustomers, 100_000));

        // Build distribution instances once — reused across all events
        IDistribution? arrDistInst = BuildDistInstance(cfg.ArrivalDist);
        IDistribution? svcDistInst = BuildDistInstance(cfg.ServiceDist);

        // Service-start times of vehicles still waiting in the queue
        var waiting = new PriorityQueue<double, double>();
        // Q(t) changes: +1 when a vehicle joins the queue, −1 when its service begins
        var queueChanges = new List<(double Time, int Delta)>();

        double currentArrival = 0;
        bool stoppedByDurationCap = false;

        for (int i = 1; i <= maxCustomers; i++)
        {
            double rArr;
            double iat;
            if (isCpMode)
            {
                if (i == 1)
                {
                    rArr = 0.0;
                    iat = 0.0;
                }
                else
                {
                    rArr = Math.Clamp(Math.Round(rng.NextDouble(), 4), MinR, MaxR);
                    iat = LookupInterarrival(rArr, cpTable!);
                }
            }
            else
            {
                rArr = Math.Clamp(Math.Round(rng.NextDouble(), 4), MinR, MaxR);
                iat = SampleDist(cfg.ArrivalDist, rArr, arrDistInst);
            }
            currentArrival += iat;

            if (currentArrival > maxDuration)
            {
                stoppedByDurationCap = true;
                break;
            }

            double rSvc = Math.Clamp(Math.Round(rng.NextDouble(), 4), MinR, MaxR);
            double svc = SampleDist(cfg.ServiceDist, rSvc, svcDistInst);
            if (isCpMode && cfg.RoundServiceTimes)
                svc = Math.Max(1.0, Math.Round(svc, MidpointRounding.AwayFromZero));

            // Find earliest available server
            int bestServer = 0;
            double earliestFree = serverFreeAt[0];
            for (int s = 1; s < numServers; s++)
            {
                if (serverFreeAt[s] < earliestFree)
                {
                    earliestFree = serverFreeAt[s];
                    bestServer = s;
                }
            }

            double svcBegins = Math.Max(currentArrival, earliestFree);
            double waitInQueue = svcBegins - currentArrival;
            double svcEnds = svcBegins + svc;
            double timeInSystem = waitInQueue + svc;

            // Vehicles whose service has started by now have left the queue
            while (waiting.Count > 0 && waiting.Peek() <= currentArrival)
                waiting.Dequeue();
            int qLenAtArrival = waiting.Count;

            if (waitInQueue > 0)
            {
                waiting.Enqueue(svcBegins, svcBegins);
                queueChanges.Add((currentArrival, +1));
                queueChanges.Add((svcBegins, -1));
            }

            double idleTime = Math.Max(0, currentArrival - earliestFree);

            serverFreeAt[bestServer] = svcEnds;
            serverBusyDuration[bestServer] += svc;

            customerRows.Add(new CustomerEventRow
            {
                CustomerNumber = i,
                ArrivalRandom = rArr,
                InterarrivalTime = Math.Round(iat, 4),
                ArrivalTime = Math.Round(currentArrival, 4),
                ServiceRandom = rSvc,
                ServiceTime = Math.Round(svc, 4),
                TimeServiceBegins = Math.Round(svcBegins, 4),
                TimeServiceEnds = Math.Round(svcEnds, 4),
                WaitingTime = Math.Round(waitInQueue, 4),
                TimeInSystem = Math.Round(timeInSystem, 4),
                QueueLengthOnArrival = qLenAtArrival,
                AssignedServer = bestServer + 1,
                IdleTimeOfServer = Math.Round(idleTime, 4)
            });
        }

        int totalServed = customerRows.Count;
        double totalSimTime = totalServed > 0 ? customerRows.Max(c => c.TimeServiceEnds) : 1.0;
        if (totalSimTime <= 0) totalSimTime = 1.0;

        // Q(t) as a time-ordered step function; area under it gives the time-average Lq
        var (timeline, queueArea) = BuildQueueTimeline(queueChanges);
        int maxQLen = timeline.Max(t => t.QLen);

        double avgIat = totalServed > 0 ? customerRows.Average(c => c.InterarrivalTime) : 0;
        double avgSvc = totalServed > 0 ? customerRows.Average(c => c.ServiceTime) : 0;
        double avgWq  = totalServed > 0 ? customerRows.Average(c => c.WaitingTime) : 0;
        double avgW   = totalServed > 0 ? customerRows.Average(c => c.TimeInSystem) : 0;
        double maxWq  = totalServed > 0 ? customerRows.Max(c => c.WaitingTime) : 0;

        // Measured time averages: Lq from the area under Q(t); L adds the vehicles in service
        double totalBusy = serverBusyDuration.Sum();
        double simLq = queueArea / totalSimTime;
        double simL  = (queueArea + totalBusy) / totalSimTime;

        double avgUtil = totalBusy / (numServers * totalSimTime);
        if (avgUtil > 1.0) avgUtil = 1.0;

        double throughput = totalSimTime > 0 ? totalServed / totalSimTime : 0;

        // Hourly breakdown (time-weighted Lq per period from Q(t))
        var hourlyRows = GenerateHourlySummary(customerRows, timeline, numServers, totalSimTime, timeUnitStr);

        // Theoretical Comparison
        var compRows = GenerateTheoreticalComparison(
            cfg, avgIat, avgSvc, avgWq, avgW, simLq, simL, avgUtil, throughput,
            totalServed, 0, null, timeUnitStr);

        // Waiting Time Distribution
        var waitDist = GenerateWaitDistribution(customerRows);

        return new DESSimulationResult(
            CustomerRows: customerRows,
            HourlyRows: hourlyRows,
            ComparisonRows: compRows,
            QueueTimeline: timeline,
            WaitDistribution: waitDist,
            AvgInterarrivalTime: avgIat,
            AvgServiceTime: avgSvc,
            AvgWaitingTime: avgWq,
            AvgSystemTime: avgW,
            AvgQueueLength: simLq,
            AvgSystemLength: simL,
            MaxQueueLength: maxQLen,
            MaxWaitingTime: maxWq,
            ServerUtilization: avgUtil,
            Throughput: throughput,
            TotalCustomersServed: totalServed,
            TotalSimTime: totalSimTime,
            TimeUnitStr: timeUnitStr,
            StoppedByDurationCap: stoppedByDurationCap,
            CustomerLimit: maxCustomers,
            BalkedCount: 0,
            PriorityKpis: null,
            Discipline: QueueDiscipline.FCFS,
            Mode: cfg.Mode,
            PoissonCpTable: cpTable
        );
    }

    private sealed class ActiveJob
    {
        public int CustomerNumber;
        public double ArrivalRandom;
        public double InterarrivalTime;
        public double ArrivalTime;
        public double ServiceRandom;
        public double ServiceTime;
        public double RemainingService;
        public double PriorityRandom;
        public int Priority;
        public string PriorityLabel = string.Empty;
        public int PreemptedCount;
        public int QueueLengthOnArrival;
        public bool HasStarted;
        public double FirstServiceBegin;
        public int AssignedServer;
        public double IdleTimeOfServer;
    }

    private struct ServerSlot
    {
        public ActiveJob? Current;
        public double CurrentStartTime;
        public double DepartureTime;
        public double LastFreeTime;
        public double BusyDuration;
    }

    private readonly record struct QueueKey(int Priority, long Rank) : IComparable<QueueKey>
    {
        public int CompareTo(QueueKey other)
        {
            int p = Priority.CompareTo(other.Priority);
            return p != 0 ? p : Rank.CompareTo(other.Rank);
        }
    }

    /// <summary>
    /// Event-driven DES supporting Non-Preemptive Priority, Preemptive-Resume Priority,
    /// finite system capacity K (balking / blocking), and optional classroom Poisson CP-table mode.
    /// </summary>
    private static DESSimulationResult RunEventDriven(DESSimConfig cfg, List<PoissonCpRow>? cpTable = null)
    {
        var rng = new Random(cfg.RandomSeed);
        bool isCpMode = cpTable != null && cpTable.Count > 0;
        int numServers = Math.Max(1, cfg.NumServers);
        int maxCustomers = isCpMode ? cpTable!.Count : Math.Max(1, cfg.CustomerLimit);
        double maxDuration = isCpMode ? double.MaxValue : (cfg.DurationLimit > 0 ? cfg.DurationLimit : double.MaxValue);
        int effectiveK = cfg.MaxQueueCapacity > 0 ? Math.Max(numServers, cfg.MaxQueueCapacity) : 0;
        bool isPriority = cfg.Discipline != QueueDiscipline.FCFS;
        bool isPreemptive = cfg.Discipline == QueueDiscipline.PriorityPreemptiveResume;

        string timeUnitStr = FormatTimeUnit(cfg.TimeUnit);
        var prioClasses = NormalizePriorityClasses(cfg.PriorityClasses);

        IDistribution? arrDistInst = BuildDistInstance(cfg.ArrivalDist);
        IDistribution? svcDistInst = BuildDistInstance(cfg.ServiceDist);

        var servers = new ServerSlot[numServers];
        for (int s = 0; s < numServers; s++)
            servers[s].DepartureTime = double.PositiveInfinity;

        var waitingQueue = new PriorityQueue<ActiveJob, QueueKey>();
        var queueChanges = new List<(double Time, int Delta)>();
        var customerRows = new List<CustomerEventRow>(Math.Min(maxCustomers, 100_000));

        int busyServerCount = 0;
        int balkedCount = 0;
        int totalArrivals = 0;
        double sumIatAllArrivals = 0;
        long arrivalSeq = 0;
        long preemptSeq = 0;
        bool stoppedByDurationCap = false;

        // Lazy arrival generator
        int nextCustNum = 1;
        double currentArrivalClock = 0.0;
        ActiveJob? nextArrival = GenerateNextArrival();

        ActiveJob? GenerateNextArrival()
        {
            if (nextCustNum > maxCustomers) return null;

            double rArr;
            double iat;
            if (isCpMode)
            {
                if (nextCustNum == 1)
                {
                    rArr = 0.0;
                    iat = 0.0;
                }
                else
                {
                    rArr = Math.Clamp(Math.Round(rng.NextDouble(), 4), MinR, MaxR);
                    iat = LookupInterarrival(rArr, cpTable!);
                }
            }
            else
            {
                rArr = Math.Clamp(Math.Round(rng.NextDouble(), 4), MinR, MaxR);
                iat = SampleDist(cfg.ArrivalDist, rArr, arrDistInst);
            }
            currentArrivalClock += iat;

            if (currentArrivalClock > maxDuration)
            {
                stoppedByDurationCap = true;
                return null;
            }

            double rSvc = Math.Clamp(Math.Round(rng.NextDouble(), 4), MinR, MaxR);
            double svc = SampleDist(cfg.ServiceDist, rSvc, svcDistInst);
            if (isCpMode && cfg.RoundServiceTimes)
                svc = Math.Max(1.0, Math.Round(svc, MidpointRounding.AwayFromZero));

            double rPrio = 0.0;
            int prio = 1;
            string prioLabel = "FCFS";
            if (isPriority)
            {
                rPrio = Math.Clamp(Math.Round(rng.NextDouble(), 4), MinR, MaxR);
                (prio, prioLabel) = SamplePriority(rPrio, prioClasses);
            }

            return new ActiveJob
            {
                CustomerNumber = nextCustNum++,
                ArrivalRandom = rArr,
                InterarrivalTime = iat,
                ArrivalTime = currentArrivalClock,
                ServiceRandom = rSvc,
                ServiceTime = svc,
                RemainingService = svc,
                PriorityRandom = rPrio,
                Priority = prio,
                PriorityLabel = prioLabel
            };
        }

        while (nextArrival != null || busyServerCount > 0)
        {
            // Find earliest departure among busy servers
            int nextDepServer = -1;
            double nextDepTime = double.PositiveInfinity;
            for (int s = 0; s < numServers; s++)
            {
                if (servers[s].Current != null && servers[s].DepartureTime < nextDepTime)
                {
                    nextDepTime = servers[s].DepartureTime;
                    nextDepServer = s;
                }
            }

            double nextArrTime = nextArrival?.ArrivalTime ?? double.PositiveInfinity;

            // Process departure first on exact timestamp tie
            if (nextDepServer >= 0 && nextDepTime <= nextArrTime)
            {
                double t = nextDepTime;
                var job = servers[nextDepServer].Current!;
                double elapsed = Math.Max(0.0, t - servers[nextDepServer].CurrentStartTime);
                servers[nextDepServer].BusyDuration += elapsed;
                job.RemainingService = 0.0;

                double timeInSystem = Math.Max(job.ServiceTime, t - job.ArrivalTime);
                double waitInQueue = Math.Max(0.0, timeInSystem - job.ServiceTime);

                customerRows.Add(new CustomerEventRow
                {
                    CustomerNumber = job.CustomerNumber,
                    ArrivalRandom = job.ArrivalRandom,
                    InterarrivalTime = Math.Round(job.InterarrivalTime, 4),
                    ArrivalTime = Math.Round(job.ArrivalTime, 4),
                    ServiceRandom = job.ServiceRandom,
                    ServiceTime = Math.Round(job.ServiceTime, 4),
                    PriorityRandom = job.PriorityRandom,
                    Priority = job.Priority,
                    PriorityLabel = job.PriorityLabel,
                    PreemptedCount = job.PreemptedCount,
                    TimeServiceBegins = Math.Round(job.FirstServiceBegin, 4),
                    TimeServiceEnds = Math.Round(t, 4),
                    WaitingTime = Math.Round(waitInQueue, 4),
                    TimeInSystem = Math.Round(timeInSystem, 4),
                    QueueLengthOnArrival = job.QueueLengthOnArrival,
                    AssignedServer = job.AssignedServer,
                    IdleTimeOfServer = Math.Round(job.IdleTimeOfServer, 4)
                });

                servers[nextDepServer].Current = null;
                servers[nextDepServer].DepartureTime = double.PositiveInfinity;
                servers[nextDepServer].LastFreeTime = t;
                busyServerCount--;

                // Dispatch next waiting customer if any
                if (waitingQueue.Count > 0)
                {
                    var nextJob = waitingQueue.Dequeue();
                    queueChanges.Add((t, -1));

                    if (!nextJob.HasStarted)
                    {
                        nextJob.HasStarted = true;
                        nextJob.FirstServiceBegin = t;
                        nextJob.AssignedServer = nextDepServer + 1;
                        nextJob.IdleTimeOfServer = 0.0;
                    }

                    servers[nextDepServer].Current = nextJob;
                    servers[nextDepServer].CurrentStartTime = t;
                    servers[nextDepServer].DepartureTime = t + nextJob.RemainingService;
                    busyServerCount++;
                }
            }
            else if (nextArrival != null)
            {
                var job = nextArrival;
                nextArrival = GenerateNextArrival();
                double t = job.ArrivalTime;

                totalArrivals++;
                sumIatAllArrivals += job.InterarrivalTime;

                int inSystem = busyServerCount + waitingQueue.Count;
                if (effectiveK > 0 && inSystem >= effectiveK)
                {
                    balkedCount++;
                    continue;
                }

                job.QueueLengthOnArrival = waitingQueue.Count;

                // Find free server (earliest LastFreeTime, lowest index on tie)
                int freeServer = -1;
                double earliestFree = double.PositiveInfinity;
                for (int s = 0; s < numServers; s++)
                {
                    if (servers[s].Current == null && servers[s].LastFreeTime < earliestFree)
                    {
                        earliestFree = servers[s].LastFreeTime;
                        freeServer = s;
                    }
                }

                if (freeServer >= 0)
                {
                    job.HasStarted = true;
                    job.FirstServiceBegin = t;
                    job.AssignedServer = freeServer + 1;
                    job.IdleTimeOfServer = Math.Max(0.0, t - servers[freeServer].LastFreeTime);

                    servers[freeServer].Current = job;
                    servers[freeServer].CurrentStartTime = t;
                    servers[freeServer].DepartureTime = t + job.RemainingService;
                    busyServerCount++;
                }
                else if (isPreemptive)
                {
                    // Find lowest-priority running customer strictly lower than job.Priority
                    // Tie-break: most recently started (largest CurrentStartTime)
                    int victimServer = -1;
                    int worstPriority = job.Priority;
                    double latestStart = double.NegativeInfinity;

                    for (int s = 0; s < numServers; s++)
                    {
                        var running = servers[s].Current!;
                        if (running.Priority > worstPriority ||
                            (running.Priority == worstPriority && running.Priority > job.Priority && servers[s].CurrentStartTime >= latestStart))
                        {
                            worstPriority = running.Priority;
                            latestStart = servers[s].CurrentStartTime;
                            victimServer = s;
                        }
                    }

                    if (victimServer >= 0)
                    {
                        var victim = servers[victimServer].Current!;
                        double elapsed = Math.Max(0.0, t - servers[victimServer].CurrentStartTime);
                        victim.RemainingService = Math.Max(0.0, victim.RemainingService - elapsed);
                        servers[victimServer].BusyDuration += elapsed;
                        victim.PreemptedCount++;

                        // Re-queue victim at the front of its priority class
                        waitingQueue.Enqueue(victim, new QueueKey(victim.Priority, --preemptSeq));
                        queueChanges.Add((t, +1));

                        // Start arriving higher-priority job immediately
                        job.HasStarted = true;
                        job.FirstServiceBegin = t;
                        job.AssignedServer = victimServer + 1;
                        job.IdleTimeOfServer = 0.0;

                        servers[victimServer].Current = job;
                        servers[victimServer].CurrentStartTime = t;
                        servers[victimServer].DepartureTime = t + job.RemainingService;
                    }
                    else
                    {
                        waitingQueue.Enqueue(job, new QueueKey(job.Priority, ++arrivalSeq));
                        queueChanges.Add((t, +1));
                    }
                }
                else
                {
                    waitingQueue.Enqueue(job, new QueueKey(job.Priority, ++arrivalSeq));
                    queueChanges.Add((t, +1));
                }
            }
        }

        // Order rows by CustomerNumber for tabular readability
        customerRows.Sort((a, b) => a.CustomerNumber.CompareTo(b.CustomerNumber));

        int totalServed = customerRows.Count;
        double totalSimTime = totalServed > 0 ? customerRows.Max(c => c.TimeServiceEnds) : Math.Max(1.0, currentArrivalClock);
        if (totalSimTime <= 0) totalSimTime = 1.0;

        var (timeline, queueArea) = BuildQueueTimeline(queueChanges);
        int maxQLen = timeline.Max(t => t.QLen);

        double avgIat = totalArrivals > 0 ? sumIatAllArrivals / totalArrivals : 0;
        double avgSvc = totalServed > 0 ? customerRows.Average(c => c.ServiceTime) : 0;
        double avgWq  = totalServed > 0 ? customerRows.Average(c => c.WaitingTime) : 0;
        double avgW   = totalServed > 0 ? customerRows.Average(c => c.TimeInSystem) : 0;
        double maxWq  = totalServed > 0 ? customerRows.Max(c => c.WaitingTime) : 0;

        double totalBusy = 0;
        for (int s = 0; s < numServers; s++) totalBusy += servers[s].BusyDuration;

        double simLq = queueArea / totalSimTime;
        double simL  = (queueArea + totalBusy) / totalSimTime;

        double avgUtil = Math.Min(1.0, totalBusy / (numServers * totalSimTime));
        double throughput = totalSimTime > 0 ? totalServed / totalSimTime : 0;

        var priorityKpis = isPriority ? BuildPriorityKpis(customerRows, prioClasses) : null;
        var hourlyRows = GenerateHourlySummary(customerRows, timeline, numServers, totalSimTime, timeUnitStr);
        var compRows = GenerateTheoreticalComparison(
            cfg, avgIat, avgSvc, avgWq, avgW, simLq, simL, avgUtil, throughput,
            totalServed, balkedCount, priorityKpis, timeUnitStr);
        var waitDist = GenerateWaitDistribution(customerRows);

        return new DESSimulationResult(
            CustomerRows: customerRows,
            HourlyRows: hourlyRows,
            ComparisonRows: compRows,
            QueueTimeline: timeline,
            WaitDistribution: waitDist,
            AvgInterarrivalTime: avgIat,
            AvgServiceTime: avgSvc,
            AvgWaitingTime: avgWq,
            AvgSystemTime: avgW,
            AvgQueueLength: simLq,
            AvgSystemLength: simL,
            MaxQueueLength: maxQLen,
            MaxWaitingTime: maxWq,
            ServerUtilization: avgUtil,
            Throughput: throughput,
            TotalCustomersServed: totalServed,
            TotalSimTime: totalSimTime,
            TimeUnitStr: timeUnitStr,
            StoppedByDurationCap: stoppedByDurationCap,
            CustomerLimit: maxCustomers,
            BalkedCount: balkedCount,
            PriorityKpis: priorityKpis,
            Discipline: cfg.Discipline,
            Mode: cfg.Mode,
            PoissonCpTable: cpTable
        );
    }

    private static List<PriorityClassConfig> NormalizePriorityClasses(List<PriorityClassConfig>? classes)
    {
        var source = (classes == null || classes.Count == 0)
            ? DESSimConfig.DefaultPriorityClasses
            : classes;

        var valid = source.Where(c => c.Probability > 0).OrderBy(c => c.Priority).ToList();
        if (valid.Count == 0)
            valid = DESSimConfig.DefaultPriorityClasses;

        double sum = valid.Sum(c => c.Probability);
        return valid.Select(c => c with { Probability = c.Probability / sum }).ToList();
    }

    private static (int Priority, string Label) SamplePriority(double rPrio, List<PriorityClassConfig> classes)
    {
        double cum = 0.0;
        for (int i = 0; i < classes.Count; i++)
        {
            cum += classes[i].Probability;
            if (rPrio <= cum || i == classes.Count - 1)
                return (classes[i].Priority, $"P{classes[i].Priority} · {classes[i].Name}");
        }
        var last = classes[^1];
        return (last.Priority, $"P{last.Priority} · {last.Name}");
    }

    private static List<PriorityKpiRow> BuildPriorityKpis(
        List<CustomerEventRow> rows, List<PriorityClassConfig> classes)
    {
        int total = rows.Count;
        var result = new List<PriorityKpiRow>(classes.Count);
        foreach (var cls in classes)
        {
            var group = rows.Where(r => r.Priority == cls.Priority).ToList();
            int count = group.Count;
            result.Add(new PriorityKpiRow
            {
                Priority = cls.Priority,
                ClassName = $"P{cls.Priority} · {cls.Name}",
                Count = count,
                SharePct = total > 0 ? Math.Round((double)count / total * 100.0, 1) : 0,
                AvgWq = count > 0 ? Math.Round(group.Average(r => r.WaitingTime), 4) : 0,
                AvgW = count > 0 ? Math.Round(group.Average(r => r.TimeInSystem), 4) : 0,
                MaxWq = count > 0 ? Math.Round(group.Max(r => r.WaitingTime), 4) : 0,
                PreemptedCount = group.Sum(r => r.PreemptedCount)
            });
        }
        return result;
    }

    private static string FormatTimeUnit(TimeUnitType unit) => unit switch
    {
        TimeUnitType.Seconds => "sec",
        TimeUnitType.Hours => "hr",
        _ => "min"
    };

    /// <summary>
    /// Sorts the +1/−1 queue changes by time and expands them into step-function points
    /// (two points per change, so the line chart draws vertical steps).
    /// </summary>
    private static (List<(double Time, int QLen)> Timeline, double Area) BuildQueueTimeline(
        List<(double Time, int Delta)> changes)
    {
        // At equal times, process service starts (−1) before arrivals (+1)
        changes.Sort((a, b) => a.Time != b.Time ? a.Time.CompareTo(b.Time) : a.Delta.CompareTo(b.Delta));

        var timeline = new List<(double Time, int QLen)>(changes.Count * 2 + 1) { (0, 0) };
        int q = 0;
        double lastT = 0, area = 0;
        foreach (var (t, delta) in changes)
        {
            area += q * (t - lastT);
            lastT = t;
            timeline.Add((t, q));
            q += delta;
            timeline.Add((t, q));
        }
        return (timeline, area);
    }

    private static double SampleDist(DistConfig dist, double u, IDistribution? distInstance)
    {
        // Every distribution uses inverse transform on u, so the displayed R produced the value.
        switch (dist.Type)
        {
            case DistType.Exponential:
                double mean = dist.Param1 > 0 ? dist.Param1 : 1.0;
                return -mean * Math.Log(u);

            case DistType.Uniform:
                double min = dist.Param1;
                double max = dist.Param2 > min ? dist.Param2 : min + 1.0;
                return min + u * (max - min);

            case DistType.Normal:
                return ((NormalDistribution)distInstance!).Quantile(u);

            case DistType.Gamma:
                return ((GammaDistribution)distInstance!).Quantile(u);

            case DistType.Deterministic:
                return dist.Param1 > 0 ? dist.Param1 : 1.0;

            default:
                return 1.0;
        }
    }

    private static IDistribution? BuildDistInstance(DistConfig dist)
    {
        return dist.Type switch
        {
            DistType.Normal => new NormalDistribution(
                dist.Param1,
                dist.Param2 > 0 ? dist.Param2 : 1.0),
            DistType.Gamma => new GammaDistribution(
                dist.Param1 > 0 ? dist.Param1 : 2.0,
                dist.Param2 > 0 ? dist.Param2 : 1.0),
            _ => null
        };
    }

    /// <summary>
    /// Theoretical mean and variance of a configured distribution, using the same
    /// parameter fallbacks as the samplers. Normal moments are untruncated, so they
    /// drift from the simulation when σ is large relative to the mean.
    /// </summary>
    public static (double Mean, double Variance) Moments(DistConfig dist)
    {
        switch (dist.Type)
        {
            case DistType.Exponential:
            {
                double mean = dist.Param1 > 0 ? dist.Param1 : 1.0;
                return (mean, mean * mean);
            }
            case DistType.Uniform:
            {
                double a = dist.Param1;
                double b = dist.Param2 > a ? dist.Param2 : a + 1.0;
                return ((a + b) / 2.0, (b - a) * (b - a) / 12.0);
            }
            case DistType.Gamma:
            {
                double k = dist.Param1 > 0 ? dist.Param1 : 2.0;
                double theta = dist.Param2 > 0 ? dist.Param2 : 1.0;
                return (k * theta, k * theta * theta);
            }
            case DistType.Deterministic:
            {
                double d = dist.Param1 > 0 ? dist.Param1 : 1.0;
                return (d, 0.0);
            }
            default: // Normal
            {
                double std = dist.Param2 > 0 ? dist.Param2 : 1.0;
                return (dist.Param1, std * std);
            }
        }
    }

    private static List<HourlySummaryRow> GenerateHourlySummary(
        List<CustomerEventRow> rows, List<(double Time, int QLen)> timeline, int servers, double totalSimTime, string unit)
    {
        if (rows.Count == 0) return [];

        double maxTime = Math.Max(totalSimTime, rows.Max(r => r.TimeServiceEnds));
        double interval = unit == "hr" ? 1.0 : unit == "sec" ? 3600.0 : 60.0;
        int totalPeriods = Math.Max(1, (int)Math.Ceiling(maxTime / interval));

        // Pre-allocate per-period accumulators for a single O(n) pass
        var arrCount  = new int[totalPeriods];
        var depCount  = new int[totalPeriods];
        var waitSum   = new double[totalPeriods];
        var qArea     = new double[totalPeriods];
        var peakQ     = new double[totalPeriods];
        var busySum   = new double[totalPeriods];

        foreach (var r in rows)
        {
            int arrBin = Math.Min((int)(r.ArrivalTime / interval), totalPeriods - 1);
            int depBin = Math.Min((int)(r.TimeServiceEnds / interval), totalPeriods - 1);

            arrCount[arrBin]++;
            depCount[depBin]++;
            waitSum[depBin] += r.WaitingTime;

            // Clip service overlap to each period
            for (int p = Math.Min(arrBin, depBin); p <= depBin && p < totalPeriods; p++)
            {
                double tStart = p * interval;
                double tEnd   = (p + 1) * interval;
                busySum[p] += Math.Max(0.0, Math.Min(r.TimeServiceEnds, tEnd)
                                          - Math.Max(r.TimeServiceBegins, tStart));
            }
        }

        // Integrate Q(t) step function per period for true time-weighted AvgQueueLength and exact PeakQueueLength
        for (int i = 0; i < timeline.Count; i++)
        {
            double segStart = timeline[i].Time;
            double segEnd = i + 1 < timeline.Count ? timeline[i + 1].Time : maxTime;
            int qVal = timeline[i].QLen;
            if (segEnd <= segStart) continue;

            int pStart = Math.Clamp((int)(segStart / interval), 0, totalPeriods - 1);
            int pEnd   = Math.Clamp((int)((segEnd - 1e-12) / interval), 0, totalPeriods - 1);
            for (int p = pStart; p <= pEnd; p++)
            {
                double tStart = p * interval;
                double tEnd   = (p + 1) * interval;
                double dt = Math.Max(0.0, Math.Min(segEnd, tEnd) - Math.Max(segStart, tStart));
                if (dt > 0)
                {
                    qArea[p] += qVal * dt;
                    if (qVal > peakQ[p]) peakQ[p] = qVal;
                }
            }
        }

        var list = new List<HourlySummaryRow>(totalPeriods);
        for (int h = 0; h < totalPeriods; h++)
        {
            double tStart = h * interval;
            double tEnd   = (h + 1) * interval;
            double periodDur = Math.Max(1e-9, Math.Min(tEnd, maxTime) - tStart);
            double avgW   = depCount[h] > 0 ? waitSum[h] / depCount[h] : 0;
            double avgQ   = qArea[h] / periodDur;
            double util   = Math.Min(1.0, busySum[h] / (servers * periodDur));

            list.Add(new HourlySummaryRow
            {
                HourPeriod        = $"Period {h + 1} ({tStart:F0}–{tEnd:F0} {unit})",
                Arrivals          = arrCount[h],
                Departures        = depCount[h],
                AvgWait           = Math.Round(avgW, 2),
                AvgQueueLength    = Math.Round(avgQ, 2),
                PeakQueueLength   = (int)peakQ[h],
                ServerUtilization = Math.Round(util * 100.0, 1)
            });
        }
        return list;
    }

    private static List<TheoreticalComparisonRow> GenerateTheoreticalComparison(
        DESSimConfig cfg, double avgIat, double avgSvc, double simWq, double simW,
        double simLq, double simL, double simRho, double simThroughput,
        int totalServed, int balkedCount, List<PriorityKpiRow>? prioKpis, string unit)
    {
        var list = new List<TheoreticalComparisonRow>();

        var (arrMean, arrVar) = cfg.Mode == SimulationMode.StochasticCpTable
            ? (cfg.PoissonLambda > 0 ? cfg.PoissonLambda : 1.0, cfg.PoissonLambda > 0 ? cfg.PoissonLambda : 1.0)
            : Moments(cfg.ArrivalDist);
        var (svcMean, svcVar) = Moments(cfg.ServiceDist);
        double theoLambda = arrMean > 0 ? 1.0 / arrMean : 1.0;
        double theoMu     = svcMean > 0 ? 1.0 / svcMean : 1.0;

        QueueMetrics? theo = null;
        PriorityQueueMetrics? prioTheo = null;
        bool isFiniteK = cfg.MaxQueueCapacity > 0;
        int effectiveK = isFiniteK ? Math.Max(cfg.NumServers, cfg.MaxQueueCapacity) : 0;

        // Match exact analytical model where available
        if (isFiniteK && cfg.ArrivalDist.Type == DistType.Exponential && cfg.ServiceDist.Type == DistType.Exponential)
        {
            (theo, _) = MMsKCalculator.Calculate(theoLambda, theoMu, cfg.NumServers, effectiveK);
        }
        else if (cfg.Discipline == QueueDiscipline.PriorityNonPreemptive
                 && cfg.NumServers == 1
                 && cfg.ArrivalDist.Type == DistType.Exponential
                 && cfg.ServiceDist.Type == DistType.Exponential
                 && !isFiniteK)
        {
            var classes = NormalizePriorityClasses(cfg.PriorityClasses)
                .Select(c => (c.Priority, c.Name, c.Probability))
                .ToList();
            (prioTheo, _) = MM1PriorityCalculator.Calculate(theoLambda, theoMu, classes);
            theo = prioTheo?.Overall;
        }
        else if (cfg.NumServers == 1 && cfg.ArrivalDist.Type == DistType.Exponential && cfg.ServiceDist.Type == DistType.Exponential)
            (theo, _) = MM1Calculator.Calculate(theoLambda, theoMu);
        else if (cfg.NumServers > 1 && cfg.ArrivalDist.Type == DistType.Exponential && cfg.ServiceDist.Type == DistType.Exponential)
            (theo, _) = MMsCalculator.Calculate(theoLambda, theoMu, cfg.NumServers);
        else if (cfg.NumServers == 1 && cfg.ArrivalDist.Type == DistType.Exponential)
            (theo, _) = MG1Calculator.Calculate(theoLambda, theoMu, svcVar);
        else if (cfg.NumServers > 1 && cfg.ArrivalDist.Type == DistType.Exponential)
            (theo, _) = MGsCalculator.Calculate(theoLambda, theoMu, cfg.NumServers, svcVar);
        else if (cfg.NumServers == 1)
            (theo, _) = GG1Calculator.Calculate(theoLambda, theoMu, arrVar, svcVar);
        else
            (theo, _) = GGsCalculator.Calculate(theoLambda, theoMu, cfg.NumServers, arrVar, svcVar);

        double simLambda = avgIat > 0 ? 1.0 / avgIat : 0;
        double simMu = avgSvc > 0 ? 1.0 / avgSvc : 0;

        AddComp(list, "Arrival Rate", "λ", $"{simLambda:F4} /{unit}", $"{theoLambda:F4} /{unit}", simLambda, theoLambda);
        AddComp(list, "Service Rate", "μ", $"{simMu:F4} /{unit}", $"{theoMu:F4} /{unit}", simMu, theoMu);

        if (theo != null)
        {
            if (isFiniteK && theo.CapacityK > 0)
            {
                int totalArr = totalServed + balkedCount;
                double simPk = totalArr > 0 ? (double)balkedCount / totalArr : 0;
                AddComp(list, $"Blocking Prob (K={theo.CapacityK})", "P_K", $"{simPk * 100:F2}%", $"{theo.BlockingProbability * 100:F2}%", simPk, theo.BlockingProbability);
                AddComp(list, "Effective Arrival Rate", "λ_eff", $"{simThroughput:F4} /{unit}", $"{theo.EffectiveLambda:F4} /{unit}", simThroughput, theo.EffectiveLambda);
            }

            AddComp(list, $"Server Utilization ({theo.ModelName})", "ρ", $"{simRho * 100:F1}%", $"{theo.Rho * 100:F1}%", simRho, theo.Rho);
            AddComp(list, "Avg Waiting Time in Queue", "Wq", $"{simWq:F4} {unit}", $"{theo.Wq:F4} {unit}", simWq, theo.Wq);
            AddComp(list, "Avg Time in System", "W", $"{simW:F4} {unit}", $"{theo.W:F4} {unit}", simW, theo.W);
            AddComp(list, "Avg Queue Length (time avg)", "Lq", $"{simLq:F4} veh", $"{theo.Lq:F4} veh", simLq, theo.Lq);
            AddComp(list, "Avg System Length (time avg)", "L", $"{simL:F4} veh", $"{theo.L:F4} veh", simL, theo.L);

            if (prioTheo != null && prioKpis != null)
            {
                foreach (var clsTheo in prioTheo.Classes)
                {
                    var clsSim = prioKpis.FirstOrDefault(p => p.Priority == clsTheo.Priority);
                    if (clsSim != null)
                    {
                        AddComp(list, $"Priority {clsTheo.Priority} Avg Wait ({clsTheo.Name})", $"Wq(P{clsTheo.Priority})",
                            $"{clsSim.AvgWq:F4} {unit}", $"{clsTheo.Wq:F4} {unit}", clsSim.AvgWq, clsTheo.Wq);
                    }
                }
            }
        }

        // Little's Law check: measured time-average L against λ_eff·W
        double effRateForLittle = isFiniteK ? simThroughput : simLambda;
        double littleL = effRateForLittle * simW;
        AddComp(list, "Little's Law check (L vs λ·W)", "L = λW", $"{simL:F4} veh", $"{littleL:F4} veh (λ·W)", simL, littleL);

        return list;
    }

    private static void AddComp(List<TheoreticalComparisonRow> list, string name, string sym, string simStr, string theoStr, double simVal, double theoVal)
    {
        double diff = theoVal != 0 ? Math.Abs(simVal - theoVal) / theoVal * 100.0 : 0;
        list.Add(new TheoreticalComparisonRow
        {
            MetricName = name,
            Symbol = sym,
            SimulatedValue = simStr,
            TheoreticalValue = theoStr,
            ErrorDelta = $"{diff:F2}%"
        });
    }

    private static List<(double WaitBin, int Count, double Pct)> GenerateWaitDistribution(List<CustomerEventRow> rows)
    {
        var list = new List<(double WaitBin, int Count, double Pct)>();
        if (rows.Count == 0) return list;

        double maxW = rows.Max(r => r.WaitingTime);
        int binCount = 6;
        double binWidth = maxW > 0 ? maxW / binCount : 1.0;

        // Single pass: bin index = floor(w / width), with the maximum folded into the last bin
        var counts = new int[binCount];
        foreach (var r in rows)
            counts[Math.Min((int)(r.WaitingTime / binWidth), binCount - 1)]++;

        for (int b = 0; b < binCount; b++)
        {
            double hi = (b + 1) * binWidth;
            double pct = (double)counts[b] / rows.Count * 100.0;
            list.Add((Math.Round(hi, 2), counts[b], Math.Round(pct, 1)));
        }

        return list;
    }
}
