using System.Runtime.InteropServices;

namespace SodorSim.Episodes;

public static class Score
{
    public const int Hz=24000;
    public static short[] Trim(byte[] pcm)
    {
        var samples=MemoryMarshal.Cast<byte,short>(pcm);
        int a=0,b=samples.Length;
        while(a<b && Math.Abs((int)samples[a])<320) a++;
        while(b>a && Math.Abs((int)samples[b-1])<320) b--;
        if(b<=a) throw new InvalidDataException("Empty recording");
        return samples[Math.Max(0,a-960)..Math.Min(samples.Length,b+1800)].ToArray();
    }
    public static float[] Envelope(short[] samples)
    {
        const int frame=Hz/50;
        var values=new float[(samples.Length+frame-1)/frame];
        float previous=0;
        for(int i=0;i<values.Length;i++)
        {
            double sum=0;
            foreach(double v in samples.AsSpan(i*frame,Math.Min(frame,samples.Length-i*frame))) sum+=v*v;
            float level=Math.Clamp((float)Math.Sqrt(sum/frame)/3600,0,1);
            previous+=(level-previous)*(level>previous?.8f:.47f);
            values[i]=MathF.Round(previous,3);
        }
        return values;
    }
    public static void Wave(string file,short[] samples)
    {
        using var w=new BinaryWriter(File.Create(file));
        w.Write("RIFF"u8);w.Write(samples.Length*2+36);w.Write("WAVEfmt "u8);w.Write(16);
        w.Write((short)1);w.Write((short)1);w.Write(Hz);w.Write(Hz*2);w.Write((short)2);w.Write((short)16);
        w.Write("data"u8);w.Write(samples.Length*2);w.Write(MemoryMarshal.AsBytes(samples.AsSpan()));
    }
    static double Tone(double hz,double t) => Math.Sin(Math.Tau*hz*t);
    public static void Mix(string folder,Episode episode,short[]?[] audio,CancellationToken token)
    {
        var samples=new short[(int)Math.Ceiling(episode.Duration*Hz)];
        var random=new Random(episode.Seed);
        int[] melody=[0,4,7,9,7,4,2,-3,0,7,11,9,5,2,4,0,9,12,7,4,5,9,2,7,4,2,0,-5,2,4,0,0];
        int[] roots=[0,-5,-3,-7,-3,-5,-7,0];
        var lines=episode.Script.Lines().ToArray();
        var whistles=lines.Select(b=>Array.IndexOf(Stories.Vehicles,b.Subject)*32+520).ToArray();
        var moves=episode.Timeline.Select(c=>c.Moves.First(m=>m.Id==lines[c.Line].Subject)).ToArray();
        int n=0;
        double duck=1;
        for(int i=0;i<samples.Length;i++)
        {
            if(i%Hz==0) token.ThrowIfCancellationRequested();
            double t=(double)i/Hz;
            if(n+1<lines.Length && t>=episode.Timeline[n+1].Start)n++;
            var cue=episode.Timeline[n];
            var b=lines[n];
            double local=t-cue.Start, voiceTime=local-.25;
            var clip=audio[n];
            int sample=(int)(voiceTime*episode.Rate*Hz);
            bool speaking=clip!=null && sample>=0 && sample<clip.Length;
            double voice=speaking?clip![sample]/32768d:0;
            duck+=((speaking?.25:1)-duck)*(speaking?.002:.00013);
            double note=t/.48, attack=note%1;
            double pitch=196*Math.Pow(2,(melody[(int)note%32]+(b.Music=="trouble"?-3:0))/12d);
            double bass=98*Math.Pow(2,roots[(int)note/4%8]/12d);
            double music=(Tone(pitch,t)+.25*Tone(pitch*2,t)+.65*Tone(bass,t))*Math.Sin(attack*Math.PI)*Math.Exp(-attack);
            double gain=local<0 || t>episode.Duration-11?.135:b.Music=="quiet"?.008:b.Music=="mischief"?.082:.054;
            double noise=random.NextDouble()*2-1;
            double fx=.002*noise;
            if(local>=0 && local<cue.Duration)
            {
                double f=whistles[n];
                double x=local-.04;
                if(x>0 && x<.9)
                {
                    double shape=Math.Sin(Math.PI*x/.9);
                    fx+=b.Sfx switch
                    {
                        "whistle"=>.11*shape*(Tone(f,x)+.45*Tone(f*1.49,x)),
                        "birds"=>.026*shape*Tone(1950+250*x,x)*Tone(4,x),
                        "brake"=>.052*shape*(Tone(930,x)+noise),
                        "coupling"=>.21*Math.Exp(-14*x)*(noise+Tone(185,x)),
                        "puff"=>.07*noise*shape, _=>0
                    };
                }
                var move=moves[n];
                double u=local/cue.Duration;
                double phase=(Math.Abs(move.To-move.From)*u*u*(3-2*u))%1;
                if(move.To!=move.From) fx+=.095*noise*Math.Exp(-phase*7)*Math.Sin(Math.PI*u);
            }
            double fade=Math.Clamp(Math.Min(t,episode.Duration-t),0,1);
            samples[i]=(short)(30600*fade*Math.Tanh(1.28*voice+music*gain*duck+fx));
        }
        Wave(Path.Combine(folder,"mix.wav"),samples);
    }
}
