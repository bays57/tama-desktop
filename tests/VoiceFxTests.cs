using System;
using System.Diagnostics;

namespace NagiDesk
{
    // Synthetic signals only. No devices, files or network access.
    internal static class VoiceFxTests
    {
        const int Rate=24000;
        static void Check(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException(reason);
        }
        static byte[] Tone(double hz,double level,int length)
        {
            byte[] pcm=new byte[length*2];
            for(int i=0;i<length;i++){
                int s=(int)Math.Round(32767*level*Math.Sin(2*Math.PI*i*hz/Rate));
                pcm[2*i]=(byte)s;pcm[2*i+1]=(byte)(s>>8);
            }
            return pcm;
        }
        static short Sample(byte[] pcm,int i)
        {
            return unchecked((short)(pcm[i*2]|(pcm[i*2+1]<<8)));
        }
        static byte[] Render(NagiVoiceFx effect,byte[] pcm,int frames)
        {
            byte[] result=new byte[pcm.Length];
            for(int i=0;i<pcm.Length;i+=frames*2){
                byte[] input=new byte[Math.Min(frames*2,pcm.Length-i)];
                Buffer.BlockCopy(pcm,i,input,0,input.Length);
                byte[] output=effect.Process(input);
                Check(output.Length==input.Length,"PCM duration");
                Buffer.BlockCopy(output,0,result,i,output.Length);
            }
            return result;
        }
        static double Gain(double hz,double warmth,double air)
        {
            var pcm=Tone(hz,.2,Rate);
            var result=Render(new NagiVoiceFx(0,warmth,air),pcm,480);
            double x=0,y=0;
            for(int i=Rate/4;i<Rate;i++){
                double a=Sample(pcm,i),b=Sample(result,i);
                x+=a*a;y+=b*b;
            }
            return 10*Math.Log10(y/x);
        }
        static void Pitch(double hz,double semitones)
        {
            var fx=new NagiVoiceFx(semitones,0,0);
            byte[] pcm=Render(fx,Tone(hz,.45,Rate*2),480);
            double target=hz*Math.Pow(2,semitones/12);
            double begin=0,end=0,cc=0,ss=0,power=0;
            int count=0,n=0;
            for(int i=Rate/3;i<pcm.Length/2;i++){
                double a=Sample(pcm,i-1),b=Sample(pcm,i);
                if(a<=0&&b>0){
                    end=i-1-a/(b-a);
                    if(count++==0)begin=end;
                }
                double angle=i*target*2*Math.PI/Rate;
                cc+=b*Math.Cos(angle);ss+=b*Math.Sin(angle);
                power+=b*b;n++;
            }
            double actual=Rate*(count-1)/(end-begin);
            double fraction=2*(cc*cc+ss*ss)/(power*n);
            Console.WriteLine("{0} Hz {1:+0.0;-0.0} st: {2:F3} Hz (target {3:F3}), fundamental {4:P2}",
                hz,semitones,actual,target,fraction);
            Check(Math.Abs(actual-target)<.15,"pitch drift");
            Check(fraction>.94,"pitch coherence");
        }
        static void Glide(double semitones)
        {
            // A voiced ramp with overtones and a trailing breath of silence.
            byte[] input=new byte[Rate*4];
            double phase=0;
            for(int i=0;i<Rate*3/2;i++){
                phase+=2*Math.PI*(105+145.0*i/Rate)/Rate;
                int s=(int)(11000*(Math.Sin(phase)+.24*Math.Sin(phase*2)+.14*Math.Sin(phase*3)));
                input[2*i]=(byte)s;input[2*i+1]=(byte)(s>>8);
            }
            var fx=new NagiVoiceFx(semitones,.25,.25);
            byte[] output=Render(fx,input,480);
            int count=0;
            for(int t=Rate/4;t<Rate*5/4;t++){
                int i=t+fx.LatencySamples;
                if(Sample(output,i-1)<=0&&Sample(output,i)>0)count++;
            }
            double expected=(105+.75*145)*Math.Pow(2,semitones/12);
            Check(Math.Abs(count-expected)<2,"glide pitch");
            for(int i=Rate*7/4;i<Rate*2;i++)Check(Sample(output,i)==0,"tail silence");
        }
        static void Main()
        {
            var raw=new byte[Rate*2];
            new Random(334).NextBytes(raw);
            var bypass=new NagiVoiceFx(0,0,0);
            Check(bypass.LatencySamples==0,"dry latency");
            byte[] dry=Render(bypass,raw,480);
            for(int i=0;i<raw.Length;i++)Check(dry[i]==raw[i],"dry PCM");
            var eq=new NagiVoiceFx(0,1,1);
            Check(eq.LatencySamples==0,"EQ latency");
            Check(Gain(75,1,0)>3&&Gain(75,-1,0)<-3,"warmth");
            Check(Gain(9000,0,1)>2.5&&Gain(9000,0,-1)<-2.5,"air");
            Check(Math.Abs(Gain(75,0,1))<.1&&Math.Abs(Gain(9000,1,0))<.1,"shelf isolation");

            var fx=new NagiVoiceFx(1.4,0,0);
            Check(fx.LatencySamples>0&&fx.LatencySamples<Rate*.060,"latency budget");
            byte[] impulse=new byte[Rate];
            impulse[2*345+1]=64;
            var filtered=Render(fx,impulse,480);
            for(int i=0;i<filtered.Length/2;i++){
                if(i==345+fx.LatencySamples)Check(Math.Abs(Sample(filtered,i)-16384)<=1,"impulse delay");
                else Check(Sample(filtered,i)==0,"transient smear");
            }
            var hot=Render(new NagiVoiceFx(-3,1,1),Tone(151,1,Rate),480);
            int peak=0;
            for(int i=0;i<Rate;i++)peak=Math.Max(peak,Math.Abs((int)Sample(hot,i)));
            Check(peak>=29000&&peak<=32440,"soft peak limit");
            var tone=Tone(237.5,.4,Rate);
            byte[] regular=Render(new NagiVoiceFx(-1.4,.35,.15),tone,480);
            byte[] irregular=Render(new NagiVoiceFx(-1.4,.35,.15),tone,137);
            for(int i=0;i<regular.Length;i++)Check(regular[i]==irregular[i],"packet dependence");
            Pitch(93.75,-3);Pitch(143.6,1.4);Pitch(192,-1.4);
            Pitch(237.5,1.4);Pitch(330,3);Pitch(440,-.7);
            Glide(-1.4);Glide(1.4);

            var fast=new NagiVoiceFx(1.4,.2,.4);
            byte[] signal=Tone(330,.4,480);
            var clock=Stopwatch.StartNew();
            for(int i=0;i<500;i++)fast.Process(signal);
            clock.Stop();
            Console.WriteLine("10 s PCM in {0} ms, latency {1} ms.",clock.ElapsedMilliseconds,fx.LatencySamples/24);
            Check(clock.ElapsedMilliseconds<3000,"real-time budget");
            Console.WriteLine("VoiceFxTests passed.");
        }
    }
}
