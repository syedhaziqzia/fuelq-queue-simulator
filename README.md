<div align="center">

<img src="Assets/AppLogo-rounded.png" alt="FuelQ Logo" width="120" height="120" />

# FuelQ — Forecourt Queueing & Simulation Studio

**A high-performance Windows desktop application built with WPF and .NET 10 for the Modeling & Simulation semester project (Group G, BSCS 6th Semester, UBIT, University of Karachi).**

*Models, analyzes, and simulates the multi-server stochastic vehicle queuing system at the Shell Petrol Pump forecourt located at Maskan Chowrangi, Gulshan-e-Iqbal, Karachi.*

[![Tests](https://img.shields.io/badge/Tests-124%20passing-brightgreen)](Tests/FuelQ.Tests)
[![.NET](https://img.shields.io/badge/.NET-10.0+-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![C#](https://img.shields.io/badge/C%23-14-239120?logo=csharp)](https://learn.microsoft.com/en-us/dotnet/csharp/)
[![WPF](https://img.shields.io/badge/UI-WPF%20Native-0078D4?logo=windows)](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/)
[![License](https://img.shields.io/badge/License-MIT-007EC6)](LICENSE)
[![Dependencies](https://img.shields.io/badge/Dependencies-Zero%20External%20NuGet-2ea44f)](FuelQ.csproj)

<p>
  <a href="#setup">Setup</a> ·
  <a href="#preview">Preview</a> ·
  <a href="#features">Features</a> ·
  <a href="#formulas">Formulas</a> ·
  <a href="#architecture">Architecture</a> ·
  <a href="#testing">Testing</a>
</p>

</div>

---

<a id="setup"></a>

## 🚀 How to Set Up & Run (Beginner-Friendly Guide)

> [!NOTE]
> **Windows Only:** The FuelQ desktop application is built with **WPF (`net10.0-windows`)** and runs **only on Windows** (Windows 10 / 11). *(The CLI test suite in `Tests/FuelQ.Tests` targets `net10.0` and works cross-platform.)*

### Option A: Run from Source (VS Code / Terminal)

If you have downloaded or cloned this project from GitHub and are using **VS Code** (or Windows PowerShell), follow these simple steps to get the app running:

#### Step 1: Install C# & .NET (If you don't have C# installed)

To run any C# program, your computer needs the free **.NET SDK** from Microsoft.

1. **Install via PowerShell (Recommended & Fastest):**
   Open PowerShell as Administrator and run:
   ```powershell
   winget install Microsoft.DotNet.SDK.10
   ```
   *(Alternatively, download the official installer directly from the [Microsoft .NET Download Portal](https://dotnet.microsoft.com/download)).*

2. **Verify Installation:**
   Close and re-open your terminal or VS Code, then type:
   ```bash
   dotnet --version
   ```
   If it displays a version number (e.g., `10.x.x`), C# and .NET are ready!

#### Step 2: Set Up VS Code

1. Open **Visual Studio Code**.
2. Press `Ctrl + Shift + X` (or click the Extensions icon on the left).
3. Search for **C#** (by Microsoft) and click **Install**.

#### Step 3: Clone, Open, and Run FuelQ

1. **Clone (or Download) the Repository:**
   Open PowerShell or your terminal and run:
   ```bash
   git clone https://github.com/syedhaziqzia/fuelq-queue-simulator.git
   cd fuelq-queue-simulator
   ```
   *(Or click **Code → Download ZIP** on GitHub and extract the folder.)*

2. **Open the Project Folder:**
   In VS Code, go to **File → Open Folder...** and select the cloned or downloaded `fuelq-queue-simulator` folder.

3. **Open the Integrated Terminal:**
   Press ``Ctrl + ` `` (backtick) or go to **Terminal → New Terminal**.

4. **Run the Project:**
   Type the following command and press **Enter**:
   ```bash
   dotnet run
   ```

   *The project will automatically compile and launch the FuelQ desktop application window.*

> **📦 Dependencies Note:** **Zero external packages or installations needed.** Everything in FuelQ (including custom charts, statistical distributions, and the simulation engine) is written in native C# / WPF.

---

### Option B: Standalone Windows `.exe` (No .NET / IDE Required)

If someone wants to run FuelQ on Windows 10/11 (64-bit) without installing .NET or an IDE:
* **From GitHub Actions:** Open the **Actions** tab → **Build Windows Single-File EXE** → download the **`FuelQ-win-x64`** artifact, extract it, and double-click `FuelQ.exe`.
* **Build Locally (from the project folder):**
  ```powershell
  dotnet publish FuelQ.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o publish/win-x64
  ```

---

<a id="preview"></a>

## 🖼️ Application Preview

### 1. Home Dashboard & Live Forecourt Demo
*Live animated Shell Maskan forecourt demonstration, workflow guide, tool navigation cards, site baseline, and Group G team roster.*

![FuelQ Home Dashboard and Live Demo](Assets/screenshot-01.png)

<details>
<summary><strong>2. Queueing Model Calculator</strong> — Analytical solvers across 12 Kendall models (M/M/1, M/M/s, M/D/1, M/Ek/1, M/G, G/G, M/M/1/K, M/M/s/K, M/M/∞, Priority M/M/1)</summary>

*Analytical solvers across 12 Kendall models (M/M/1, M/M/s, M/D/1, M/Ek/1, M/G/1, M/G/s, G/G/1, G/G/s, M/M/1/K, M/M/s/K, M/M/∞, and Non-Preemptive Cobham Priority M/M/1) with live traffic intensity, utilization, blocking probability P_K, effective arrival rate λ_eff, per-class priority metrics, and stability badges.*

![Queueing Model Calculator](Assets/screenshot-02.png)

</details>

<details>
<summary><strong>3. Discrete Event Simulator (DES)</strong> — FCFS &amp; Priority (Non-Preemptive / Preemptive-Resume), Capacity K &amp; theoretical verification</summary>

*Stochastic simulation engine supporting FCFS, Non-Preemptive Priority, and Preemptive-Resume Priority (2 or 3 classes via inverse-transform R_prio), optional system capacity K (balked/blocked KPI), custom distributions (Exponential, Normal, Uniform, Gamma, Deterministic), Per-Priority KPI Summary, and theoretical verification. Runs are ended by the simulation time T (default 480 min = one shift), so the number of vehicles N(T) is a random output; R independent replications (fresh seed each run unless one is typed) report N(T), Wq, Lq and ρ as mean ± 95% CI against λT.*

![Discrete Event Simulator](Assets/screenshot-03.png)

</details>

<details>
<summary><strong>4. Empirical Data &amp; Chi-Square Goodness-of-Fit</strong> — 300-vehicle Group G field dataset, shift filter, IQR outliers &amp; Pearson χ² test</summary>

*300-vehicle Group G field observations (`Shell_Maskan_Field_Observations.csv`, loaded by default), 320-vehicle synthetic baseline, or flexible CSV upload (14-column or minimal 1/2/3-column CSVs), shift/window filter, IQR outlier detection on service times, observed distribution histograms, and Pearson Chi-Square (χ²) test for both Inter-Arrival Time and Service Time against Exponential, Normal, Uniform, or Gamma distributions.*

![Empirical Data and Chi-Square Test](Assets/screenshot-04.png)

</details>

<details>
<summary><strong>5. Model Comparison &amp; Congestion Sensitivity</strong> — Side-by-side matrix &amp; Lq vs. ρ curve</summary>

*Side-by-side analytical vs. DES simulation matrix, Lq vs. ρ congestion sensitivity curve, and forecourt efficiency gain metrics.*

![Model Comparison and Sensitivity Curve](Assets/screenshot-05.png)

</details>

---

<a id="features"></a>

## 🌟 Key Features

* **Analytical Queueing Solvers:** Exact and approximation solutions for **12 Kendall models**: **M/M/1**, **M/M/s** (Erlang-C), **M/D/1**, **M/E<sub>k</sub>/1**, **M/G/1** (Pollaczek-Khinchine), **M/G/s** (Allen-Cunneen), **G/G/1** (Kingman), **G/G/s**, **M/M/1/K**, **M/M/s/K** (blocking probability `P_K` and `λ_eff`), **M/M/∞**, and **M/M/1 Priority** (Cobham non-preemptive per-class `Wq` and `W`).
* **Discrete Event Simulator (DES Simulator page):** Supports **FCFS** (exact Lindley-recursion inverse-transform table), **Non-Preemptive Priority**, and **Preemptive-Resume Priority** (configurable 2 or 3 classes sampled via `R_prio`, with Per-Priority KPI Summary and preemption tracking), optional **finite system capacity `K`** with Balked/Blocked KPI, and **Exponential, Normal, Uniform, Gamma (Erlang-k), and Deterministic** distributions.
* **Forecourt-Specific Modeling:** Event-list DES for Shell Maskan with a 70/30 motorcycle/car fleet mix (a model parameter) and cash vs. card lane segregation, with shortest-queue pump routing.
* **Observation Data & Goodness-of-Fit:** 300-vehicle **Group G real field dataset** (default) plus a 320-vehicle synthetic baseline, **flexible CSV loader** (supports full 14-column CSVs as well as minimal 1/2/3-column CSVs with header aliases or timestamp-derived IAT), shift/window filter, IQR outlier detection on service times, and a **Pearson Chi-Square (χ²) Goodness-of-Fit test** (α = 0.05) for **both Inter-Arrival Time and Service Time** against Exponential, Normal, Uniform, and Gamma distributions.
* **Model Benchmarking & Sensitivity:** Side-by-side analytical vs. simulated validation, Lq vs. ρ sensitivity curves, and one-click LaTeX table exports.
* **AI Prompts & Engineering Audit:** Complete transparency log of prompt engineering and architectural validation *(hidden by default — toggle with `Ctrl + Shift + A` or 5 quick clicks on the FuelQ logo)*.

---

<a id="formulas"></a>

## 📐 Mathematical Formulas Reference

| Kendall Model | Queue Length (L<sub>q</sub>) / Wait Time (W<sub>q</sub>) Formula | Classification |
| :--- | :--- | :--- |
| **M/M/1** | `Lq = ρ² / (1 - ρ)` | Exact closed-form |
| **M/M/s** | `Lq = [C(s, a) · ρ] / (1 - ρ)` *(where C(s, a) is Erlang-C)* | Exact closed-form |
| **M/G/1** | `Wq = [λ · (σ² + 1/μ²)] / [2 · (1 - ρ)]` *(Pollaczek-Khinchine)* | Exact mean-value |
| **M/G/s** | `Wq ≈ [(1 + Cs²) / 2] · Wq(M/M/s)` *(Allen-Cunneen)* | Approximation |
| **G/G/1** | `Wq ≈ [(Ca² + Cs²) / 2] · [ρ / (1 - ρ)] · (1 / μ)` *(Kingman)* | Heavy-traffic approximation |
| **G/G/s** | `Wq ≈ [(Ca² + Cs²) / 2] · Wq(M/M/s)` *(Allen-Cunneen)* | Approximation |
| **M/D/1** | `Lq = ρ² / [2 · (1 - ρ)]` *(Deterministic service, σ = 0)* | Exact closed-form |
| **M/Ek/1** | `Lq = [(1 + k) / (2k)] · [ρ² / (1 - ρ)]` *(Erlang-k service)* | Exact closed-form |
| **M/M/1/K** | `P_K = P₀ · aᴷ`, `λ_eff = λ(1 - P_K)`, `Wq = Lq / λ_eff` | Exact finite-capacity |
| **M/M/s/K** | `P_n = (aⁿ/n!)P₀` (`n < s`), `(aˢ/s!)(a/s)ⁿ⁻ˢ P₀` (`s ≤ n ≤ K`) | Exact finite-capacity |
| **M/M/∞** | `Lq = 0`, `Wq = 0`, `L = λ/μ`, `W = 1/μ`, `P(n) = e⁻ᵃ aⁿ/n!` | Exact infinite-server |
| **M/M/1 Priority** | `Wq_k = W₀ / [(1 - σ_{k-1})(1 - σ_k)]`, `W₀ = Σ(λ_j/μ_j²)` *(Cobham NP)* | Exact non-preemptive |

---

<a id="architecture"></a>

## 🔄 Architecture & Data Flow

<div align="center">

`Empirical Data (CSV / Synthetic)`
<br>↓<br>
`IQR Outliers & Pearson χ² Test`
<br>↓<br>
`Analytical Solvers & DES Engine`
<br>↓<br>
`Model Comparison & LaTeX Export`

</div>

---

## 🏗️ Repository Structure

```
fuelq-queue-simulator/
├── .github/workflows/             # CI workflow to build standalone single-file FuelQ.exe
├── Assets/                        # Visual assets (app icon, logo, UI screenshots)
│   ├── AppIcon.ico
│   ├── AppLogo.jpg
│   ├── AppLogo-rounded.png
│   └── screenshot-01..05.png
├── Controls/                      # Custom WPF DrawingContext vector charts
│   └── SimpleWpfChart.cs
├── Distributions/                 # Exponential, Normal (Marsaglia polar / inverse CDF),
│                                  # Uniform, Gamma, Erlang, Poisson samplers
├── Models/                        # Analytical queue calculators & QueueMetrics record
├── Simulation/                    # GeneralDESimulator (FCFS + Priority / Capacity K DES) & ForecourtSimulator
├── Statistics/                    # Dataset generator/loader, IQR outliers, Chi-Square test
├── Tests/FuelQ.Tests/             # Zero-dependency verification suite (see Testing)
├── Views/                         # UI Views (XAML & code-behind)
├── App.xaml / App.xaml.cs         # Application entry point & dark theme styles
├── MainWindow.xaml / .cs          # Shell navigation host & sidebar
└── FuelQ.csproj                   # Project configuration (.NET 10 WPF)
```

---

<a id="testing"></a>

## 🧪 Testing

The calculation and simulation logic has an automated verification suite that needs no extra packages. From the `fuelq-queue-simulator` folder, run:

```bash
dotnet run --project Tests/FuelQ.Tests
```

It prints `PASS` / `FAIL` for each check and ends with a summary (**124 checks**, exit code 0 means everything passed). The checks cover:

* all 12 analytical formulas (including `M/M/1/K`, `M/M/s/K`, `M/M/∞`, and Cobham Priority `M/M/1` with Kleinrock conservation) against known textbook values;
* the DES engine against queueing theory, including FCFS baseline stability, Non-Preemptive & Preemptive-Resume priority ordering and work conservation, `M/D/1`, finite capacity `K` blocking, the `Q(t)` timeline, and Little's Law;
* the stochastic customer count: time-based runs give a different N(T) per seed, and over 100 replications the mean and variance of N(T) match λT (Poisson);
* inverse-transform samplers, flexible CSV ingestion (14-column and minimal CSVs), IQR outliers, and Inter-Arrival / Service Time χ² goodness-of-fit tests;
* the numbers quoted on the Audit page, which must match what the code actually computes.

---

## 👥 Academic Context & Team Credits

| Attribute | Information |
| :--- | :--- |
| **Course** | Modeling & Simulation |
| **Supervisor** | **Dr. Shaista Rais** |
| **Institution** | **Department of Computer Science (UBIT), University of Karachi** |
| **Semester** | BSCS 6th Semester |
| **Lead Developer & Architect** | **Syed Haziq Zia Naqvi** |
| **Project Group (Group G)** | • Muhammad Noman<br>• Syed Abdul Ali Naqvi<br>• Hasan Kamran<br>• Syed Muhammad Ahmed<br>• Syed Abeer Bin Haider<br>• Usama Khan |
| **Study Site** | Shell Petrol Pump, Maskan Chowrangi, Gulshan-e-Iqbal, Karachi |

---

## 📄 License & Specifications

This project is licensed under the [MIT License](LICENSE).
Feel free to use and adapt this project for academic and educational purposes.
