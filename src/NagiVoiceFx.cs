using System;

namespace NagiDesk
{
    // One instance per continuous 24 kHz, mono, little-endian PCM16 stream.
    // Single writer. No locks, external DSP, device I/O or utterance buffering.
    internal sealed class NagiVoiceFx
    {
        const int Rate=24000, Delay=1152, Mask=4095, MinPeriod=45, MaxPeriod=348;
        const int LookAhead=416; // maximum synthesis hop at -3 semitones
        readonly double[] raw=new double[Mask+1], analysis=new double[Mask+1];
        readonly double[] mix=new double[Mask+1], weight=new double[Mask+1];
        readonly double[] scores=new double[MaxPeriod+4];
        readonly double ratio;
        readonly Shelf low,high;
        readonly bool bypass,shift;
        long position;
        double center,prevSource,prevPeriod,mean;

        public NagiVoiceFx(double semitones,double warmth,double air)
        {
            semitones=Clamp(semitones,3);
            warmth=Clamp(warmth,1);air=Clamp(air,1);
            shift=semitones!=0;
            bypass=!shift&&warmth==0&&air==0;
            ratio=Math.Pow(2,semitones/12);
            low=new Shelf(310,3.5*warmth,false);
            high=new Shelf(4450,3*air,true);
        }
        static double Clamp(double value,double limit)
        {
            return Double.IsNaN(value)?0:Math.Max(-limit,Math.Min(limit,value));
        }
        public int LatencySamples {get{return shift?Delay:0;}}
        public byte[] Process(byte[] pcm)
        {
            if(pcm==null)throw new ArgumentNullException("pcm");
            if((pcm.Length&1)!=0)throw new ArgumentException("Incomplete PCM16 sample.","pcm");
            if(bypass)return pcm;
            var output=new byte[pcm.Length];
            for(int i=0;i<pcm.Length;i+=2){
                double x=unchecked((short)(pcm[i]|(pcm[i+1]<<8)))/32768.0;
                if(shift)x=Pitch(x);
                x=high.Filter(low.Filter(x));
                // Smooth knee, unity gain through ordinary speech peaks.
                double over=Math.Abs(x)-.84;
                if(over>0)x=Math.Sign(x)*(.84+.15*Math.Tanh(over/.15));
                int sample=(int)Math.Round(32767*x);
                output[i]=unchecked((byte)sample);
                output[i+1]=unchecked((byte)(sample>>8));
            }
            return output;
        }

        // First-order shelves with a bilinear transform. The gain at the
        // corner is the geometric mean of the low and high frequency gains.
        sealed class Shelf
        {
            readonly double b0,b1,a1;
            double state;
            internal Shelf(double hz,double db,bool upper)
            {
                if(db==0){b0=1;return;}
                double g=Math.Pow(10,db/20),w=Math.Tan(Math.PI*hz/Rate);
                double k=w*(upper?Math.Sqrt(g):1/Math.Sqrt(g));
                double hi=upper?g:1,lo=upper?1:g;
                b0=(hi+lo*k)/(1+k);
                b1=(lo*k-hi)/(1+k);
                a1=(k-1)/(1+k);
            }
            internal double Filter(double x)
            {
                double y=b0*x+state;
                state=b1*x-a1*y;
                if(Math.Abs(state)<1e-25)state=0;
                return y;
            }
        }

        double Pitch(double x)
        {
            long n=position++;
            int index=(int)(n&Mask);
            raw[index]=x;
            // A short low-pass and DC blocker affect only period detection.
            double smooth=(x+raw[(index-1)&Mask]+raw[(index-2)&Mask]+raw[(index-3)&Mask])*.25;
            mean+=(smooth-mean)*.012;
            analysis[index]=smooth-mean;
            long t=n-Delay;
            while(center<=t+LookAhead)Grain();
            if(t<0)return 0;
            int read=(int)(t&Mask);
            double y=weight[read]>.00001?mix[read]/weight[read]:raw[read];
            weight[read]=mix[read]=0;
            return y;
        }

        // Normalized autocorrelation, comparing windows on either side of
        // the candidate center. The energy term also rejects sharp onsets.
        double Correlation(int start,int lag,int length,int stride)
        {
            double dot=0,energy=0;
            for(int i=start;i<start+length;i+=stride){
                double a=analysis[i&Mask],b=analysis[(i+lag)&Mask];
                dot+=a*b;energy+=a*a+b*b;
            }
            return 2*dot/(energy+.0001);
        }
        static double Offset(double a,double b,double c)
        {
            double d=2*b-a-c;
            return d>1e-9?Clamp(.5*(c-a)/d,.5):0;
        }
        double Period(int at)
        {
            double best=0;
            for(int p=MinPeriod-3;p<=MaxPeriod+3;p+=3){
                double v=Correlation(at-168-p/2,p,336,3);
                scores[p]=v;
                if(p>=MinPeriod&&p<=MaxPeriod&&v>best)best=v;
            }
            if(best<(prevPeriod>0?.56:.68))return 0;
            // Prefer the shortest strong peak, avoiding octave errors on
            // vowel harmonics. Resolve the maximum at sub-sample precision.
            for(int p=MinPeriod;p<=MaxPeriod;p+=3){
                if(scores[p]<best-.085||scores[p]<scores[p-3]||scores[p]<scores[p+3])continue;
                int start=at-168-p/2;
                int peak=p;
                double max=0;
                for(int k=p-3;k<=p+3;k++){
                    double s=Correlation(start,k,336,1);
                    scores[k]=s;
                    if(s>max){max=s;peak=k;}
                }
                if(peak==p-3||peak==p+3)return p;
                return Math.Max(MinPeriod,Math.Min(MaxPeriod,
                    peak+Offset(scores[peak-1],max,scores[peak+1])));
            }
            return 0;
        }

        // Match neighboring pitch marks by their local waveforms. Reusing
        // or skipping whole cycles changes pitch without moving syllables.
        double Source(double period)
        {
            if(prevPeriod==0||Math.Abs(prevPeriod-period)>.22*period)return center;
            int count=(int)Math.Round((center-prevSource)/period);
            if(count<=0)return prevSource;
            int expected=(int)Math.Round(count*period);
            int radius=(int)(period*.10);
            int half=(int)Math.Min(96,period*.48);
            int start=(int)((long)Math.Round(prevSource)&Mask)-half;
            double best=0;
            int lag=expected;
            for(int k=expected-radius;k<=expected+radius;k++){
                double v=Correlation(start,k,2*half,2);
                if(v>best){best=v;lag=k;}
            }
            if(best<.42)return center;
            double left=Correlation(start,lag-1,2*half,2);
            double right=Correlation(start,lag+1,2*half,2);
            double matched=prevSource+lag+Offset(left,best,right);
            return Math.Abs(matched-center)<=.65*period?matched:center;
        }
        void Grain()
        {
            double period=Period((int)((long)Math.Round(center)&Mask));
            double hop=period==0?120:period/ratio;
            double radius=period==0?120:Math.Max(period,hop);
            double source=period==0?center:Source(period);
            // TD-PSOLA. Leave each grain at its natural sample rate to keep
            // formants, and use the original timeline for fricatives and air.
            double delta=source-center;
            int shiftSamples=(int)Math.Floor(delta);
            double f=delta-shiftSamples;
            // Cubic interpolation for a fractional pitch mark.
            double a=-.5*f*(1-f)*(1-f),d=-.5*f*f*(1-f);
            double b=1-f-2*a+d,c=f+a-2*d;
            long first=(long)Math.Ceiling(center-radius);
            long last=(long)Math.Floor(center+radius);
            for(long i=Math.Max(0,first);i<=last;i++){
                double w=.5+.5*Math.Cos(Math.PI*(i-center)/radius);
                int dst=(int)(i&Mask),src=(dst+shiftSamples)&Mask;
                double value=a*raw[(src-1)&Mask]+b*raw[src]+c*raw[(src+1)&Mask]+d*raw[(src+2)&Mask];
                mix[dst]+=value*w;
                weight[dst]+=w;
            }
            prevSource=source;prevPeriod=period;
            center+=hop;
        }
    }
}
