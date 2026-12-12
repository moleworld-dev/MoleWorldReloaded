using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Geometry;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.CutFruit;

public sealed partial class CutFruitGame
{
    private void DrawRound(DrawingContext g,float left,float top,float scale,Action<string,float,float,int,Color> drawText)
    {
        void Frame(string name,Vector2 center,float zoom=1,float angle=0)
        {
            float rad = angle*MathF.PI/180;
            float cs = MathF.Cos(rad)*zoom*scale, sn = MathF.Sin(rad)*zoom*scale;
            var transform = Transform2D.Identity;
            transform.M00=cs; transform.M01=-sn; transform.M10=sn; transform.M11=cs;
            g.DrawImageMatrix(atlas,ref transform,frames[name],left+center.X*scale,top+center.Y*scale);
        }
        void Digits(int number,float x,float y,float zoom,bool alignRight=false)
        {
            string digits=number.ToString(System.Globalization.CultureInfo.InvariantCulture);
            float width=24*digits.Length;
            float center=x+(alignRight ? -width*.5f : width*.5f);
            for(int i=0;i<digits.Length;i++)
                Frame("digit"+digits[i],new(center+(24*i+12-width*.5f)*zoom,y),zoom);
        }
        void Label(string label,Vector2 at,Color color,double until)
        {
            float life=(float)(until-clock);
            if(life<=0) return;
            float em=40*Math.Clamp(life/.1f,0,1);
            float half=label.Sum(ch=>ch<128 ? .25f : .5f)*em;
            float x=Math.Clamp(at.X,half,1024-half)-half;
            float y=Math.Clamp(at.Y,em/2,768-em/2)-em/2;
            drawText(label,left+x*scale,top+y*scale,Math.Max(1,(int)MathF.Round(em*scale)),color);
        }
        foreach(var mark in splashes)
        {
            var tint=JuiceColor[mark.Kind];
            int alpha=(int)(255*Math.Clamp(1-(clock-mark.Started)/mark.Duration,0,1));
            g.SetColorizeImages(true); g.SetColor(new Color(tint.Red,tint.Green,tint.Blue,alpha));
            Frame(mark.Frame,mark.Position);
        }
        g.SetColorizeImages(false);
        foreach(var f in fruit)
        {
            if(f.SliceAge<0)
            {
                string name=f.Kind==8 && (int)(f.Age*24)%2==1 ? "bomb2" : Whole[f.Kind];
                Frame(name,f.Position,1,f.Angle);
            }
            else if(f.Kind==8) Frame(Explosion[Math.Clamp((int)(f.SliceAge*24),0,4)],f.Position);
            else if(f.SliceAge<4f/24) Frame(Burst[f.Kind][(int)(f.SliceAge*24)],f.Position,1,f.Angle);
            else
            {
                float elapsed=f.SliceAge-4f/24;
                float x=elapsed*f.Speed.X;
                Vector2 halfOffset=new(x,f.HalfOffset*f.SliceDirection*.5f);
                Frame(Halves[f.Kind][0],f.Position-halfOffset,1,f.Angle-elapsed*210);
                Frame(Halves[f.Kind][1],f.Position+halfOffset,1,f.Angle+elapsed*210);
            }
        }
        foreach (var flash in flashes)
        {
            float fade=(float)Math.Clamp(1-(clock-flash.Started)/.3,0,1);
            g.SetColorizeImages(true); g.SetColor(new Color(255,255,255,(int)(255*fade)));
            Frame("light",flash.Position,flash.Scale*fade,flash.Angle);
        }
        g.SetColorizeImages(false);
        DrawBlade(g,left,top,scale);
        if(keyboard)
        {
            int px=(int)(left+pointer.X*scale), py=(int)(top+pointer.Y*scale);
            int radius=(int)(10*scale);
            g.SetColor(Color.White);
            g.DrawLine(px-radius,py,px+radius,py); g.DrawLine(px,py-radius,px,py+radius);
        }
        Frame("sg",new(157+frames["sg"].Width*.5f,36));
        Digits(HitCount,248,36,1+(float)Math.Clamp((scorePulse-clock)/.3,0,1));
        var timer=frames["timeleft"];
        Frame("timeleft",new(934-timer.Width*.5f,20+timer.Height*.5f));
        Digits((int)Math.Ceiling(secondsLeft),994,32,1,alignRight:true);
        for(int i=0;i<earnedStarAt.Length;i++)
        {
            if(double.IsNaN(earnedStarAt[i])) continue;
            float age=(float)(clock-earnedStarAt[i]), t=Math.Clamp(age,0,1);
            Vector2 start=new(512,-39.5f), end=new(512+(i-1)*100,44.25f);
            g.SetColorizeImages(true); g.SetColor(new Color(255,255,255,(int)(255*t)));
            Frame("mg_star_1",Vector2.Lerp(start,end,t),4-3*t,1080*t);
            if(age is >=1 and <1.6f)
            {
                float spread=(age-1)/.6f;
                g.SetColor(new Color(255,255,255,(int)(255*(1-spread))));
                for(int j=0;j<20;j++)
                {
                    float a=j*MathF.Tau/20;
                    Frame("mg_star_1",end+new Vector2(MathF.Cos(a),MathF.Sin(a))*(40+j%15)*spread,.08f*(1-spread));
                }
            }
            g.SetColorizeImages(false);
        }
        Label("连击 "+comboCount,comboAt,new Color(254,235,67),comboUntil);
        Label(extraValue<0 ? "时间 -5" : "时间 +2",extraAt,extraValue<0 ? new Color(0,191,243) : new Color(152,254,91),extraUntil);
    }

    private static readonly Color[] JuiceColor = [
        new(197,215,96),new(255,131,131),new(197,215,96),new(197,215,96),
        new(255,131,131),new(255,255,0),new(197,215,96),Color.White
    ];

    private void DrawBlade(DrawingContext g,float left,float top,float scale)
    {
        if(trail.Count<2) return;
        Rect frame=frames["streak"+bladeType];
        int last=trail.Count-1;
        float u0=(frame.X+.5f)/atlas.Width, u1=(frame.X+frame.Width-.5f)/atlas.Width;
        float v0=(frame.Y+.5f)/atlas.Height, v1=(frame.Y+frame.Height-.5f)/atlas.Height;
        TriVertex Vertex(Vector2 p,float u,float v,float opacity) =>
            new(left+p.X*scale,top+p.Y*scale,u,v,((uint)(255*Math.Clamp(opacity,0,1))<<24)|0x00ffffffu);
        for(int i=1;i<=last;i++)
        {
            Vector2 a=trail[i-1].Pos,b=trail[i].Pos;
            Vector2 d=b-a;
            if(d.LengthSquared()<.01f) continue;
            Vector2 normal=Vector2.Normalize(new(-d.Y,d.X));
            float f0=(i-1)/(float)last, f1=i/(float)last;
            Vector2 widthA=normal*(1+11*f0), widthB=normal*(1+11*f1);
            float opacity=(float)(1-(clock-trail[i].Time)/.16);
            float ua=u0+(u1-u0)*f0, ub=u0+(u1-u0)*f1;
            var va=Vertex(a-widthA,ua,v0,opacity); var vb=Vertex(a+widthA,ua,v1,opacity);
            var vc=Vertex(b-widthB,ub,v0,opacity); var vd=Vertex(b+widthB,ub,v1,opacity);
            g.DrawTriangleTex(atlas,va,vb,vc);
            g.DrawTriangleTex(atlas,vb,vd,vc);
        }
    }
}
