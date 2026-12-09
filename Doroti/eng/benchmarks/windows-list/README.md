# Windows list comparison

Use Flutter 3.50.2 stable, Tauri core 2.13.0 and the candidate NuGet feed on the same Windows desktop. The generated apps contain a Search field and 100 fixed-height rows that display the same local Record Box JPEG. Package and measure the three apps serially on an idle desktop.

From the repository root, set `$run` to a new directory and `$feed` to the candidate package directory. Each test command uses the repository's 20-minute limit.

```powershell
$guard = (Resolve-Path Doroti/eng/run-with-timeout.py).Path
$bench = (Resolve-Path Doroti/eng/benchmarks/windows-list).Path
python $guard python "$bench/prepare.py" $run $feed
Push-Location "$run/doroti"
python $guard dotnet publish windows/ListBench.Windows.csproj -c Release -p:PublishAot=true --artifacts-path "$run/doroti-build" -o "$run/doroti-native"
Pop-Location
Push-Location "$run/flutter"
python $guard flutter.bat build windows --release
Pop-Location
Push-Location "$run/tauri"
python $guard npx.cmd --yes --package @tauri-apps/cli@2 tauri build --bundles nsis
Pop-Location
python $guard python "$bench/measure.py" --doroti "$run/doroti-native/ListBench.Windows.exe" --flutter "$run/flutter/build/windows/x64/runner/Release/list_bench.exe" --tauri "$run/tauri/target/release/list-bench.exe" --output "$run/display.json"
```

The meter uses Python with `mss`, `numpy` and `psutil`. Keep the test window visible. It sizes the client to 720×1000 physical pixels, enters five letters and sends twelve wheel inputs. It rotates launch order across three runs. Startup ends when it observes colored thumbnails at two locations. The scrolling statistic measures intervals between changes in a DWM-synchronized screen capture. The capture interval is recorded alongside it. Process-family working set includes WebView children and can count shared pages more than once. Report the installed Edge WebView2 runtime separately from the Tauri installer size.
