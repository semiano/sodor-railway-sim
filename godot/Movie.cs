using Godot;
using System.Diagnostics;
using Path=System.IO.Path;

namespace Branchworks;

sealed class Movie : IDisposable
{
    public const int Fps=25;
    readonly Process encoder;
    readonly string output;
    readonly string pending;
    public Movie(string root,string folder,int width,int height)
    {
        output=Path.Combine(folder,"episode.mp4");
        pending=Path.Combine(folder,"rendering.mp4");
        string local=Path.Combine(root,".tools","ffmpeg");
        string exe=System.Environment.GetEnvironmentVariable("SODOR_FFMPEG") ??
            (Directory.Exists(local)?Directory.EnumerateFiles(local,"ffmpeg.exe",SearchOption.AllDirectories).FirstOrDefault():null) ?? "ffmpeg";
        var start=new ProcessStartInfo(exe) { UseShellExecute=false,RedirectStandardInput=true,CreateNoWindow=true };
        start.Environment.Remove("OPENAI_API_KEY");
        foreach(string value in new[]{"-hide_banner","-loglevel","error","-y","-f","rawvideo","-pixel_format","rgb24",
            "-video_size",$"{width}x{height}","-framerate",Fps.ToString(),"-i","pipe:0","-i",Path.Combine(folder,"mix.wav"),
            "-map_metadata","-1","-c:v","libx264","-preset","veryfast","-crf","18","-pix_fmt","yuv420p",
            "-c:a","aac","-b:a","128k","-movflags","+faststart","-shortest",pending}) start.ArgumentList.Add(value);
        encoder=Process.Start(start)!;
    }
    public void Write(Image frame)
    {
        frame.Convert(Image.Format.Rgb8);
        encoder.StandardInput.BaseStream.Write(frame.GetData());
    }
    public void Finish()
    {
        encoder.StandardInput.Close();
        encoder.WaitForExit();
        if(encoder.ExitCode!=0) throw new IOException("Video encoding failed");
        File.Move(pending,output,true);
    }
    public void Dispose()
    {
        if(!encoder.HasExited) { encoder.Kill(); encoder.WaitForExit(); }
        encoder.Dispose();
        File.Delete(pending);
    }
}
