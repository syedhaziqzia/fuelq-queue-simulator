using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using FuelQ.Distributions;

namespace FuelQ.Statistics;

/// <summary>
/// Manages the Shell Maskan observation dataset:
/// generates a 300-row SYNTHETIC baseline (deliberately bursty arrivals and bimodal service times),
/// uniform service times) and supports loading real field CSVs via file path.
/// The synthetic baseline is not field data: a χ² test on it only
/// demonstrates the method, it does not validate the site.
/// </summary>
public static class DatasetIngestionEngine
{
    private static readonly string CsvRelativePath = Path.Combine("Data", "Shell_Maskan_Queue_Data.csv");

    public static string GetCsvPath() =>
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, CsvRelativePath);

    /// <summary>
    /// Loads the built-in Group G Shell Maskan field dataset (300 second-precision observations
    /// across Morning, Afternoon, Evening Peak, and Night shifts, with Group G observer attributions).
    /// </summary>
    public static List<ForecourtObservationRecord> LoadEmbeddedFieldDataset() =>
        GroupGFieldDataset.Create();

    /// <summary>
    /// Generates 300 synthetic baseline rows (deliberately bursty arrivals and sharply bimodal
    /// service times so all Chi-Square H0 tests reject) using the same 11-column schema as
    /// Group G field data, and saves them to disk.
    /// </summary>
    public static List<ForecourtObservationRecord> GenerateAndSave(int seed = 2026)
    {
        var records = Generate(seed);
        SaveToDisk(records);
        return records;
    }

    /// <summary>Generate 300 inconsistent synthetic baseline records in memory without saving.</summary>
    public static List<ForecourtObservationRecord> Generate(int seed = 2026)
    {
        var rng = new Random(seed);
        var records = new List<ForecourtObservationRecord>(300);

        (string Name, int Count, double StartSec)[] shifts =
        [
            ("Morning",   43,  10 * 3600.0 + 15 * 60.0),
            ("Afternoon", 100, 14 * 3600.0 + 10 * 60.0),
            ("Evening",   107, 17 * 3600.0 + 5 * 60.0),
            ("Night",     50,  20 * 3600.0 + 30 * 60.0)
        ];

        int id = 1;
        foreach (var (shiftName, count, startSec) in shifts)
        {
            double clockSec = startSec;
            double[] serverFree = [startSec, startSec, startSec, startSec];

            for (int j = 0; j < count; j++)
            {
                // Bursty / clustered arrivals: 5 rapid arrivals (1–4 s) followed by a long 150–210 s lull
                // This breaks Exponential, Normal, Uniform, Gamma, and Poisson assumptions simultaneously.
                double iat = j == 0
                    ? 0.0
                    : (j % 6 == 0 ? 150.0 + rng.NextDouble() * 60.0 : 1.0 + rng.NextDouble() * 3.0);
                iat = Math.Round(iat, 1);
                clockSec += iat;

                bool isBike = rng.NextDouble() < 0.70;
                string vtype = isBike ? "Bike" : "Car";

                // Sharply bimodal service durations (18–26 s vs 135–165 s) so all service distributions reject H0
                double svcDuration = isBike
                    ? Math.Round(18.0 + rng.NextDouble() * 8.0, 1)
                    : Math.Round(135.0 + rng.NextDouble() * 30.0, 1);

                int sIdx = j % 4;
                string server = $"Server {sIdx + 1}";
                double approach = 6.0 + rng.NextDouble() * 14.0;
                double svcStart = Math.Max(clockSec + approach, serverFree[sIdx]);
                double svcEnd = svcStart + svcDuration;
                serverFree[sIdx] = svcEnd;
                double totalSystem = svcEnd - clockSec;

                records.Add(new ForecourtObservationRecord
                {
                    VehicleId          = $"SYN-{id++:D3}",
                    VehicleType        = vtype,
                    ArrivalTime        = SecToHHMMSS(clockSec),
                    InterArrivalTime   = iat,
                    ServiceStartTime   = SecToHHMMSS(svcStart),
                    ServiceDuration    = svcDuration,
                    DispensingDuration = 0.0,
                    PaymentMethod      = server,
                    FuelGrade          = "Synthetic",
                    ExtraService       = shiftName,
                    ReceiptIssued      = false,
                    ServiceEndTime     = SecToHHMMSS(svcEnd),
                    TotalSystemTime    = Math.Round(totalSystem, 1),
                    IsOutlier          = false
                });
            }
        }

        return records;
    }

    /// <summary>
    /// Load records from an absolute CSV file path. Supports both the full 14-column
    /// Shell Maskan format and flexible/minimal CSVs with fewer columns (header-based
    /// mapping with common aliases, automatic IAT derivation from ArrivalTime, and
    /// headerless 1/2/3-column numeric fallbacks). Returns empty list on error.
    /// </summary>
    /// <param name="path">Absolute path to the CSV file. Must exist and be a .csv file.</param>
    public static List<ForecourtObservationRecord> LoadFromCsv(string path) =>
        LoadFromCsv(path, out _);

    /// <summary>
    /// Overload that also reports how many malformed/unparseable data rows were skipped.
    /// </summary>
    public static List<ForecourtObservationRecord> LoadFromCsv(string path, out int skippedRows)
    {
        skippedRows = 0;
        var records = new List<ForecourtObservationRecord>();

        if (string.IsNullOrWhiteSpace(path))
            return records;

        // Security: only allow .csv extension to prevent loading arbitrary files
        if (!string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase))
            return records;

        if (!File.Exists(path)) return records;

        var lines = new List<string>();
        foreach (var raw in File.ReadLines(path))
        {
            if (!string.IsNullOrWhiteSpace(raw))
                lines.Add(raw);
        }
        return ParseCsvLines(lines, out skippedRows);
    }

    private static List<ForecourtObservationRecord> ParseCsvLines(List<string> lines, out int skippedRows)
    {
        skippedRows = 0;
        var records = new List<ForecourtObservationRecord>();
        if (lines.Count == 0) return records;

        var firstCols = SplitCsvLine(lines[0]);
        var colMap = DetectHeaderColumns(firstCols);
        bool hasHeader = colMap.Count > 0 || !LooksLikeDataRow(firstCols);
        int startIndex = hasHeader ? 1 : 0;

        // If headers weren't recognized by name, infer positional layout from the first data row
        if (colMap.Count == 0 && startIndex < lines.Count)
        {
            var sampleCols = SplitCsvLine(lines[startIndex]);
            colMap = InferPositionalColumns(sampleCols);
        }

        bool totalHeaderIsMinutes = hasHeader
            && colMap.TryGetValue("TotalSystemTime", out int totCol)
            && totCol < firstCols.Count
            && firstCols[totCol].Contains("(min", StringComparison.OrdinalIgnoreCase);

        double? prevArrivalSec = null;
        string? prevSession = null;
        double cumulativeClock = 0.0;

        for (int idx = startIndex; idx < lines.Count; idx++)
        {
            var cols = SplitCsvLine(lines[idx]);
            if (cols.Count == 0) continue;

            string GetStr(string key, string fallback = "") =>
                colMap.TryGetValue(key, out int c) && c < cols.Count && !string.IsNullOrWhiteSpace(cols[c])
                    ? cols[c].Trim()
                    : fallback;

            bool TryGetNum(string key, out double val)
            {
                val = 0;
                return colMap.TryGetValue(key, out int c) && c < cols.Count && TryParseD(cols[c], out val);
            }

            bool hasIat = TryGetNum("InterArrivalTime", out double iat);
            bool hasSvc = TryGetNum("ServiceDuration", out double svc);
            bool hasDisp = TryGetNum("DispensingDuration", out double disp);
            bool hasTotal = TryGetNum("TotalSystemTime", out double total);

            string arrStr = GetStr("ArrivalTime");
            string svcStartStr = GetStr("ServiceStartTime");
            string svcEndStr = GetStr("ServiceEndTime");
            string sessionStr = GetStr("ExtraService");

            bool hasArrSec = TryParseTimeToSeconds(arrStr, out double arrSec);
            bool hasStartSec = TryParseTimeToSeconds(svcStartStr, out double startSec);
            bool hasEndSec = TryParseTimeToSeconds(svcEndStr, out double endSec);

            bool sessionChanged = !string.IsNullOrEmpty(sessionStr)
                && prevSession != null
                && !sessionStr.Equals(prevSession, StringComparison.OrdinalIgnoreCase);

            // Derive IAT from consecutive ArrivalTime values if IAT column is missing.
            // Reset at session/shift boundaries so multi-hour gaps between recording sessions
            // are never treated as vehicle inter-arrival times.
            if (!hasIat && hasArrSec)
            {
                if (prevArrivalSec.HasValue && !sessionChanged)
                {
                    iat = Math.Max(0.0, arrSec - prevArrivalSec.Value);
                }
                else
                {
                    // If numeric cumulative clock (not HH:mm:ss time-of-day), first arrival gap = arrSec
                    iat = (!sessionChanged && TryParseD(arrStr, out _) && arrSec >= 0) ? arrSec : 0.0;
                }
                hasIat = true;
            }
            if (hasArrSec) prevArrivalSec = arrSec;
            if (!string.IsNullOrEmpty(sessionStr)) prevSession = sessionStr;

            // Derive ServiceDuration from ServiceStartTime and ServiceEndTime if missing
            if (!hasSvc && hasStartSec && hasEndSec && endSec >= startSec)
            {
                svc = endSec - startSec;
                hasSvc = true;
            }

            // Skip completely malformed/non-numeric rows (need at least one core timing metric)
            if (!hasIat && !hasSvc)
            {
                skippedRows++;
                System.Diagnostics.Debug.WriteLine($"[DatasetIngestionEngine] Skipping malformed row {idx + 1}.");
                continue;
            }

            if (iat < 0) iat = 0;
            if (svc < 0) svc = 0;
            cumulativeClock += iat;

            if (!hasTotal)
            {
                total = hasArrSec && hasEndSec && endSec >= arrSec ? endSec - arrSec : svc;
            }
            else if (totalHeaderIsMinutes)
            {
                // Prefer exact second-level Departure - Arrival when available; otherwise convert minutes → seconds
                total = hasArrSec && hasEndSec && endSec >= arrSec ? endSec - arrSec : total * 60.0;
            }

            string receiptRaw = GetStr("ReceiptIssued");
            bool receipt = receiptRaw.Equals("True", StringComparison.OrdinalIgnoreCase) ||
                           receiptRaw.Equals("Yes", StringComparison.OrdinalIgnoreCase) ||
                           receiptRaw == "1";

            records.Add(new ForecourtObservationRecord
            {
                VehicleId          = GetStr("VehicleId", $"VEH-{records.Count + 1:D3}"),
                VehicleType        = GetStr("VehicleType", "Unknown"),
                ArrivalTime        = string.IsNullOrEmpty(arrStr) ? SecToHHMMSS(cumulativeClock) : arrStr,
                InterArrivalTime   = Math.Round(iat, 4),
                ServiceStartTime   = string.IsNullOrEmpty(svcStartStr) ? "—" : svcStartStr,
                ServiceDuration    = Math.Round(svc, 4),
                DispensingDuration = hasDisp ? Math.Round(disp, 4) : 0.0,
                PaymentMethod      = GetStr("PaymentMethod", "Unknown"),
                FuelGrade          = GetStr("FuelGrade", "Unknown"),
                ExtraService       = GetStr("ExtraService", "None"),
                ReceiptIssued      = receipt,
                ServiceEndTime     = string.IsNullOrEmpty(svcEndStr) ? "—" : svcEndStr,
                TotalSystemTime    = Math.Round(total, 4),
                IsOutlier          = false
            });
        }
        return records;
    }

    private static List<string> SplitCsvLine(string line)
    {
        var result = new List<string>();
        bool inQuotes = false;
        var current = new System.Text.StringBuilder();

        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (ch == ',' && !inQuotes)
            {
                result.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(ch);
            }
        }
        result.Add(current.ToString());
        return result;
    }

    private static string NormalizeHeader(string raw)
    {
        var sb = new System.Text.StringBuilder(raw.Length);
        bool inParens = false;
        foreach (char c in raw.Trim())
        {
            if (c == '(') { inParens = true; continue; }
            if (c == ')') { inParens = false; continue; }
            if (inParens) continue;
            if (char.IsLetterOrDigit(c))
                sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    private static Dictionary<string, int> DetectHeaderColumns(List<string> headers)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < headers.Count; i++)
        {
            string norm = NormalizeHeader(headers[i]);
            string? canonical = norm switch
            {
                "vehicleid" or "vehid" or "id" or "customerid" or "custid" or "customernumber" or "custno" or "customer" or "srno" or "index" => "VehicleId",
                "vehicletype" or "type" or "vehicle" or "class" or "category" => "VehicleType",
                "arrivaltime" or "arrival" or "arrtime" or "timestamp" or "time" => "ArrivalTime",
                "interarrivaltime" or "interarrival" or "iat" or "arrivalgap" or "headway" or "gap" or "timebetweenarrivals" => "InterArrivalTime",
                "servicestarttime" or "servicestart" or "svcstart" or "starttime" or "timeservicebegins" or "start" => "ServiceStartTime",
                "serviceduration" or "servicetime" or "service" or "svc" or "svctime" or "svcduration" or "duration" or "fuelingtime" or "fuelingduration" => "ServiceDuration",
                "dispensingduration" or "dispensingtime" or "dispensing" or "disp" or "pumptime" => "DispensingDuration",
                "paymentmethod" or "payment" or "paymethod" or "pay" or "server" => "PaymentMethod",
                "fuelgrade" or "fuel" or "fueltype" or "grade" or "recordedby" or "observer" or "member" => "FuelGrade",
                "extraservice" or "extra" or "addon" or "session" or "shift" => "ExtraService",
                "receiptissued" or "receipt" => "ReceiptIssued",
                "serviceendtime" or "serviceend" or "svcend" or "endtime" or "timeserviceends" or "departuretime" or "departure" or "end" => "ServiceEndTime",
                "totalsystemtime" or "systemtime" or "timeinsystem" or "totaltime" or "turnaround" or "sojourntime" or "w" => "TotalSystemTime",
                _ => null
            };

            if (canonical != null && !map.ContainsKey(canonical))
                map[canonical] = i;
        }
        return map;
    }

    private static bool LooksLikeDataRow(List<string> cols)
    {
        int numericCount = 0;
        foreach (var c in cols)
        {
            if (TryParseD(c, out _) || TimeSpan.TryParse(c.Trim(), CultureInfo.InvariantCulture, out _))
                numericCount++;
        }
        return numericCount > 0;
    }

    private static Dictionary<string, int> InferPositionalColumns(List<string> sampleCols)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int n = sampleCols.Count;

        if (n >= 14 && TryParseD(sampleCols[3], out _) && TryParseD(sampleCols[5], out _))
        {
            // Classic 14-column Shell Maskan format
            map["VehicleId"]          = 0;
            map["VehicleType"]        = 1;
            map["ArrivalTime"]        = 2;
            map["InterArrivalTime"]   = 3;
            map["ServiceStartTime"]   = 4;
            map["ServiceDuration"]    = 5;
            map["DispensingDuration"] = 6;
            map["PaymentMethod"]      = 7;
            map["FuelGrade"]          = 8;
            map["ExtraService"]       = 9;
            map["ReceiptIssued"]      = 10;
            map["ServiceEndTime"]     = 11;
            map["TotalSystemTime"]    = 12;
        }
        else if (n == 1 && TryParseD(sampleCols[0], out _))
        {
            map["InterArrivalTime"] = 0;
        }
        else if (n == 2 && TryParseD(sampleCols[0], out _) && TryParseD(sampleCols[1], out _))
        {
            map["InterArrivalTime"] = 0;
            map["ServiceDuration"]  = 1;
        }
        else if (n >= 3 && !TryParseD(sampleCols[0], out _) && TryParseD(sampleCols[1], out _) && TryParseD(sampleCols[2], out _))
        {
            // e.g. VehicleId, InterArrivalTime, ServiceDuration[, ...]
            map["VehicleId"]        = 0;
            map["InterArrivalTime"] = 1;
            map["ServiceDuration"]  = 2;
        }
        else
        {
            // General fallback: first two numeric columns become IAT and ServiceDuration
            var numCols = new List<int>();
            for (int i = 0; i < n; i++)
                if (TryParseD(sampleCols[i], out _))
                    numCols.Add(i);

            if (numCols.Count >= 1) map["InterArrivalTime"] = numCols[0];
            if (numCols.Count >= 2) map["ServiceDuration"]  = numCols[1];
        }

        return map;
    }

    private static bool TryParseTimeToSeconds(string raw, out double seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (TryParseD(raw, out seconds)) return true;
        if (TimeSpan.TryParse(raw.Trim(), CultureInfo.InvariantCulture, out var ts))
        {
            seconds = ts.TotalSeconds;
            return true;
        }
        if (DateTime.TryParse(raw.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            seconds = dt.TimeOfDay.TotalSeconds;
            return true;
        }
        return false;
    }

    /// <summary>Persist records to the Data/ folder as CSV.</summary>
    public static void SaveToDisk(List<ForecourtObservationRecord> records)
    {
        string path = GetCsvPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        using var sw = new StreamWriter(path, append: false);
        sw.WriteLine("Session,Server,Recorded By,Vehicle Type,Vehicle ID,Arrival,Service Start," +
                     "Departure,Service Duration (sec),Wait Before Service (min),Time in System (min)");
        foreach (var r in records)
            sw.WriteLine(string.Join(",",
                r.ExtraService, r.PaymentMethod, r.FuelGrade, r.VehicleType, r.VehicleId,
                r.ArrivalTime, r.ServiceStartTime, r.ServiceEndTime,
                r.ServiceDuration.ToString("F1", CultureInfo.InvariantCulture),
                r.WaitBeforeServiceMin.ToString("F2", CultureInfo.InvariantCulture),
                r.TimeInSystemMin.ToString("F2", CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// Filters observation records to a time-of-day window [startHour, endHour) in 24-hour clock
    /// so non-stationary multi-shift CSVs can be analyzed one stationary period at a time.
    /// Supports overnight wraparound (e.g. 21 to 6).
    /// </summary>
    public static List<ForecourtObservationRecord> FilterByTimeWindow(
        IList<ForecourtObservationRecord> records, int startHour, int endHour)
    {
        var filtered = new List<ForecourtObservationRecord>(records.Count);
        foreach (var r in records)
        {
            if (!TryParseTimeToSeconds(r.ArrivalTime, out double sec)) continue;
            int hour = ((int)Math.Floor(sec / 3600.0) % 24 + 24) % 24;
            bool inWindow = startHour < endHour
                ? hour >= startHour && hour < endHour
                : hour >= startHour || hour < endHour;
            if (inWindow) filtered.Add(r);
        }
        return filtered;
    }

    private static string SecToHHMMSS(double totalSeconds)
    {
        var ts = TimeSpan.FromSeconds(totalSeconds % 86400);
        return ts.ToString(@"hh\:mm\:ss");
    }

    // Invariant culture so "3.0" parses the same on comma-decimal Windows locales
    private static bool TryParseD(string s, out double v) =>
        double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
}
