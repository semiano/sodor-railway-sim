using Godot;

namespace Branchworks;

sealed class FrameMeter
{
    readonly bool enabled = OS.GetCmdlineUserArgs().Contains("--benchmark");
    ulong start;
    int frames, samples;
    double fps, process;

    public bool Done(string look)
    {
        if (!enabled) return false;
        ulong now = Time.GetTicksUsec();
        if (start == 0) start = now + 5_000_000;
        if (now < start) return false;
        double seconds = (now - start) / 1e6;
        frames++;
        process += Performance.GetMonitor(Performance.Monitor.TimeProcess);
        if (seconds >= samples + 1)
        {
            fps += Performance.GetMonitor(Performance.Monitor.TimeFps);
            samples++;
        }
        if (seconds < 60) return false;
        GD.Print($"Benchmark {look} {DisplayServer.WindowGetSize()}: {frames} frames / {seconds:F3}s, {frames/seconds:F2} FPS, " +
            $"{1000*seconds/frames:F2} ms/frame; monitors {fps/samples:F2} FPS, {1000*process/frames:F2} ms process");
        return true;
    }
}
