using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;

namespace NagiDesk
{
    // Look at every frame, also between the gestures: Reo has two front paws and one hind foot, never more or
    // less. They keep their shape, and a foot that carries him stays where it is.
    internal static class ReoPawTests
    {
        internal static void Check(bool ok,string test)
        {
            if(!ok)throw new InvalidOperationException("Reo paws: "+test);
        }

        // On foot he keeps to the lower edge. From higher up he flies there first.
        static void Route()
        {
            var work=new Rect(-1920,-206,1880,1024);var size=new Size(276,310);
            var bounds=RoamPlanner.Bounds(work,size);
            foreach(double drop in new[]{0,1,60,123,125,400,700}){
                var plan=new RoamPlanner(5){OnFoot=true};
                var p=new Point(-900,bounds.Bottom-drop);
                bool walks=drop<.4*size.Height;int walked=0,flown=0;double longest=0;
                for(int i=0;i<60*60;i++){
                    bool flying=plan.Flying;var before=p;
                    p=plan.Step(RoamMode.Edge,work,size,p,1/60.0,false);
                    double step=p.X-before.X;
                    Check(p.Y>=before.Y-34&&p.Y<=bounds.Bottom+.001&&p.X>=bounds.Left-.001&&p.X<=bounds.Right+.001,"work area");
                    if(plan.Walking||plan.Paced!=0){
                        Check(Math.Abs(plan.Paced*size.Width-step)<1e-9,"paced distance");
                        Check(step==0||Math.Abs(p.Y-bounds.Bottom)<1e-9,"walking in the air from "+drop);
                        longest=Math.Max(longest,Math.Abs(step)*60);
                        Check(plan.Standing,"walking without standing");
                    }else Check(step==0||!plan.Standing,"gliding along the edge");
                    if(plan.Flying&&!flying){if(plan.Walking)walked++;else flown++;}
                    if(!flying&&Math.Abs(before.Y-bounds.Bottom)<1)Check(plan.Standing,"resting on the edge");
                }
                Check(flown==(walks?0:1)&&walked>2,"flew "+flown+" and walked "+walked+" times from "+drop);
                Check(longest<.21*size.Width,"walking pace "+longest);
                plan.Step(RoamMode.Stay,work,size,p,1/60.0,false);Check(!plan.Standing,"stay");
            }
            // Everyone else goes on as before.
            var wings=new RoamPlanner(5);var q=new Point(-900,bounds.Bottom);
            for(int i=0;i<60*20;i++){
                q=wings.Step(RoamMode.Edge,work,size,q,1/60.0,false);
                Check(!wings.Standing&&!wings.Walking&&wings.Paced==0,"flying looks do not walk");
            }
        }

        [STAThread]static int Main()
        {
            try{
                Route();
                new Familiar(Look.Reo).CheckGestures();
                new Familiar(Look.Reo).CheckInterruptions();
                foreach(int rate in new[]{30,60,144})foreach(bool flip in new[]{false,true})
                    new Familiar(Look.Reo).CheckWalk(rate,flip);
                Console.WriteLine("PASS: Reo keeps his paws, their shape and their footing.");
                return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }

    internal sealed partial class Familiar
    {
        static readonly string[] Everything=IdleActs.Concat(ReoActs).Concat(new[]{"idle","wave","happy","fly","nod","spin",
            "think","thinkpose","listen","speak","voicing","settling","sleep","snack"}).ToArray();

        // The paws do not depend on the thousands of points of the coat.
        void Undress(){bones=new Bone[0];frame=new Point3D[0];}

        internal void CheckGestures()
        {
            Undress();double t=3,most=0;
            foreach(string mood in Everything)
                for(double age=0;age<4.4;age+=1/60.0,t+=1/60.0){
                    double length=ActDuration(mood);
                    bool over=length>0&&age>=length;
                    Animate(t,.3,-.2,over?"idle":mood,over?age-length:age);
                    most=Math.Max(most,solar.CheckPaws(this,mood+" at "+age.ToString("F2")));
                }
            Console.WriteLine("farthest step of a paw within a frame: "+most.ToString("F1"));
        }

        // Someone speaks to him in the middle of a gesture.
        internal void CheckInterruptions()
        {
            Undress();double t=3,most=0;
            foreach(string first in new[]{"reoCross","reoHero","reoRoar","reoProud","wave","happy"})
                foreach(string next in new[]{"idle","speak","wave","happy","reoCross","reoHero"})
                    foreach(double cut in new[]{.35,.5,.62,1.4}){
                        for(double age=0;age<cut;age+=1/60.0,t+=1/60.0){
                            Animate(t,0,0,first,age);most=Math.Max(most,solar.CheckPaws(this,first));
                        }
                        for(double age=0;age<.6;age+=1/60.0,t+=1/60.0){
                            Animate(t,0,0,next,age);most=Math.Max(most,solar.CheckPaws(this,first+" to "+next+" after "+cut));
                        }
                    }
            Console.WriteLine("and when a gesture is broken off: "+most.ToString("F1"));
        }

        // A real stroll in a window that moves by whole pixels, at 150 %.
        internal void CheckWalk(int rate,bool flip)
        {
            Undress();if(flip)Mirror();
            var plan=new RoamPlanner(rate){OnFoot=true};
            var work=new Rect(0,0,1500,900);var size=new Size(276,310);
            var place=new Point(flip?300:1000,RoamPlanner.Bounds(work,size).Bottom);place.X=Math.Round(place.X*1.5)/1.5;
            double t=3,dt=1.0/rate;
            solar.CheckSteps(null,0,flip);
            for(int i=0;i<rate*30;i++,t+=dt){
                var before=place;
                place=plan.Step(RoamMode.Edge,work,size,place,dt,false);
                place.X=Math.Round(place.X*1.5)/1.5;
                if(plan.Paced!=0)plan.Paced=(place.X-before.X)/size.Width;
                Travel(plan,dt);Animate(t,0,0,"idle",.2);
                solar.CheckPaws(this,"walking");
                solar.CheckSteps(this,place.X*ViewWidth/size.Width,flip);
            }
            solar.CheckSteps(this,double.NaN,flip);
        }

        sealed partial class SolarReo
        {
            Point3D[] last;
            Point[] stood;
            int[] steps;
            double shortest,longest,slip,sunk;

            // The middle of a cut paw is a point of its net.
            static Point3D Middle(Limb limb)
            {
                return limb.placed[Array.FindIndex(limb.shape,q=>q.X==0&&q.Y==0)];
            }

            internal double CheckPaws(Familiar f,string when)
            {
                Action<bool,string> check=(ok,test)=>ReoPawTests.Check(ok,test+", "+when);
                check(coat.Material==(loose?bare:f.awake),"feet in the coat");
                if(!loose)check(limbs.All(limb=>limb.Shown==0),"painted feet and cut ones at once");
                foreach(var limb in limbs.Where(any=>any.Shown>0)){
                    var a=limb.shape;var b=limb.placed;
                    for(int i=0;i<a.Length;i++){
                        int j=(i*7+a.Length/2)%a.Length;
                        double before=(a[i]-a[j]).Length,after=(new Point(b[i].X,b[i].Y)-new Point(b[j].X,b[j].Y)).Length;
                        check(Math.Abs(before-after)<1e-6,"a paw is pulled out of shape");
                        check(Math.Abs(b[i].Z)<900,"depth");
                    }
                }
                // Every paw is somewhere, and only there.
                var now=new Point3D[3];
                for(int i=0;i<3;i++){
                    var forms=i==Rear?new[]{limbs[Rear]}:new[]{limbs[i],limbs[Raised+i],limbs[Folded+i]};
                    var seen=forms.Where(limb=>limb.Shown>0).ToArray();
                    if(!loose){now[i]=f.FacePoint(Home[i].X,Home[i].Y,0);continue;}
                    // While it turns over, the palm covers the foot before the foot is gone.
                    check(seen.Aggregate(1.0,(gap,limb)=>gap*(1-limb.Shown))<.02,"paw "+i+" fades away");
                    now[i]=Middle(seen[0]);
                    foreach(var limb in seen)check((Middle(limb)-now[i]).Length<90&&Math.Abs(Middle(limb).X-now[i].X)<1e-6&&
                        Math.Abs(Middle(limb).Y-now[i].Y)<19,"paw "+i+" is in two places");
                }
                double most=0;
                if(last!=null)for(int i=0;i<3;i++){
                    double jump=(new Point(now[i].X,now[i].Y)-new Point(last[i].X,last[i].Y)).Length;
                    check(jump<125,"paw "+i+" jumps by "+jump.ToString("F0"));most=Math.Max(most,jump);
                }
                last=now;return most;
            }

            internal void CheckSteps(Familiar f,double window,bool flip)
            {
                Action<bool,string> check=ReoPawTests.Check;
                if(f==null){stood=new Point[3];steps=new int[3];shortest=1e9;longest=slip=sunk=0;return;}
                if(double.IsNaN(window)){
                    Console.WriteLine("{0} {1} {2} steps of {3:F0} to {4:F0}, slip {5:F2}, sunk {6:F2}",steps[0],steps[1],steps[2],shortest,longest,slip,sunk);
                    check(steps.Min()>9&&steps.Max()-steps.Min()<=steps.Max()/3+3,"all the feet walk");
                    check(slip<1&&sunk<.5,"a foot slides over the ground");
                    return;
                }
                check(!(feet[Near].stepping&&(feet[Far].stepping||feet[Rear].stepping)),"a foot carries him");
                if(hold<.995||ground<.995){for(int i=0;i<3;i++)stood[i]=new Point(double.NaN,0);return;}
                check(loose,"cut feet while he walks");
                for(int i=0;i<3;i++){
                    if(feet[i].stepping){
                        if(!double.IsNaN(stood[i].X)&&stood[i].Y!=0)stood[i].Y=0;
                        continue;
                    }
                    var p=f.root.Transform.Transform(Middle(limbs[i]));
                    double x=window+(flip?-p.X:p.X);
                    if(!double.IsNaN(stood[i].X)){
                        double way=Math.Abs(x-stood[i].X);
                        if(stood[i].Y==0){steps[i]++;if(way>30){shortest=Math.Min(shortest,way);longest=Math.Max(longest,way);}}
                        else{slip=Math.Max(slip,way);sunk=Math.Max(sunk,Math.Abs(p.Y-stood[i].Y));}
                    }
                    if(double.IsNaN(stood[i].X)||stood[i].Y==0)stood[i]=new Point(x,p.Y);
                }
            }
        }
    }
}
