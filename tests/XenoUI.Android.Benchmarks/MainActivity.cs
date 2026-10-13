using Android.App;
using Android.OS;
using Android.Widget;

[Activity(Name = "com.xenoui.benchmarks.MainActivity", Label = "XenoUI benchmarks",
    MainLauncher = true, Exported = true)]
public sealed class MainActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var status = new TextView(this) { Text = "XenoUI device benchmark running…" };
        SetContentView(status);
        string directory = GetExternalFilesDir(null)!.AbsolutePath;
        if (Intent?.GetBooleanExtra("gc-stress", false) == true)
        {
            SetContentView(new DeviceFrameBenchmarkView(this, directory, gcStress: true));
            return;
        }
        _ = Task.Run(() =>
        {
            try
            {
                string path = Path.Combine(directory, "runtime-benchmark.json");
                using (var writer = new StreamWriter(path)) RuntimeBenchmark.Run(writer);
                Android.Util.Log.Info("XenoBenchmark", "COMPLETE " + path);
                RunOnUiThread(() => SetContentView(new DeviceFrameBenchmarkView(this, directory)));
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(directory, "benchmark-error.txt"), error.ToString());
                Android.Util.Log.Error("XenoBenchmark", error.ToString());
                RunOnUiThread(() => status.Text = "Benchmark failed.\n" + error.Message);
            }
        });
    }
}
