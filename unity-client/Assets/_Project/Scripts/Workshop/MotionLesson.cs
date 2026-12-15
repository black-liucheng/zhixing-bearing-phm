using System;
using UnityEngine;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    internal sealed class MotionLesson : IDisposable
    {
        static readonly string[] Cases={"正常间隙","外圈损伤","内圈损伤","滚子偏斜"};
        static readonly string[] Notes={
            "看两排滚子与滚道之间的间隙。外圈不动，内圈带动滚子与保持架。",
            "留意外圈顶部的橙色剥落点。滚子依次通过，损伤位置固定。",
            "留意绿色内圈的橙色剥落点。它跟随内圈转动，会追上标记滚子。",
            "青色滚子偏斜 14°。对比两条轴线，观察端面损伤怎样随它翻转。"
        };
        static readonly float[] Rates={.25f,.5f,1};
        static readonly Color Mint=new Color32(99,232,218,255), Gold=new Color32(255,197,87,255),
            Faint=new Color32(172,201,206,255), Bar=new Color32(39,78,85,255),
            Ink=new Color32(12,27,35,255), White=new Color32(234,246,247,255);
        internal readonly MotionRig Rig;
        internal double Time {get;private set;}
        internal bool Playing=true, Cross, Axes=true;
        internal int Rate=0, Sample=3;
        internal Vector2 Orbit;
        internal float Zoom=1;
        internal bool Manual;
        bool dirty=true;
        int capture;
        GUIStyle small,main,title,selected;
        const double Seconds=12;
        public MotionLesson(AxleBoxPart box) { Rig=new MotionRig(box); }
        internal void Tick(double delta)
        {
            if(!Playing)return;
            double next=Time+delta*Rates[Rate]/Seconds;
            Time=next-Math.Floor(next);
            dirty=true;
        }
        internal void Seek(double phase)
        {
            Playing=false;Time=Math.Max(0,Math.Min(1,phase));dirty=true;
        }
        internal void Step()
        {
            double next=Time+1.0/120;
            Seek(next>1.0000001?next-1:next);
        }
        internal void Choose(int index) { Sample=index;dirty=true; }
        internal void Plane(bool cross) { Cross=cross;Orbit=Vector2.zero;Zoom=1;dirty=true; }
        internal void Render()
        {
            if(!dirty)return;
            Rig.Render(this);dirty=false;
        }
        static void Fill(Rect rect,Color color)
        {
            var c=GUI.color;GUI.color=color;GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=c;
        }
        void Text(Rect r,string s,Color c,GUIStyle style=null)
        {
            var st=style??small;
            st.normal.textColor=c;
            GUI.Label(r,s,st);
        }
        bool Button(float x,float y,float w,string s,bool active=false)
        {
            return GUI.Button(new Rect(x,y,w,31),s,active?selected:GUI.skin.button);
        }
        void Styles()
        {
            if(small!=null)return;
            small=new GUIStyle(GUI.skin.label){fontSize=13,wordWrap=false,alignment=TextAnchor.MiddleLeft};
            main=new GUIStyle(small){fontSize=15,fontStyle=FontStyle.Bold};
            title=new GUIStyle(main){fontSize=21};
            selected=new GUIStyle(GUI.skin.button){fontStyle=FontStyle.Bold};
            selected.normal.background=GUI.skin.button.onNormal.background;
            selected.normal.textColor=Mint;
        }
        // Sample contact phases follow only the artificial 1:2:-6 animation.
        // A tracked roller encounters the fixed or moving mark once per circuit.
        void Timeline(float width)
        {
            Rect track=new Rect(11,466,width-22,27);
            int count=Sample==3?6:Sample==0?0:1;
            float offset=Sample==1?.75f:Sample==2?.25f:0;
            float y=track.center.y;
            Fill(new Rect(track.x,y-2,track.width,4),Bar);
            Fill(new Rect(track.x,y-2,(float)Time*track.width,4),Mint);
            for(int j=0;j<=12;j++) Fill(new Rect(track.x+track.width*j/12,y+5,1,4),Faint);
            for(int j=0;j<count;j++)
            {
                float x=track.x+track.width*(offset+(float)j/count);
                Fill(new Rect(x-1.5f,y-9,3,13),Gold);
            }
            Fill(new Rect(track.x+track.width*(float)Time-4,y-9,8,18),White);
            var evt=Event.current;
            int id=GUIUtility.GetControlID(FocusType.Passive);
            if(evt.type==EventType.MouseDown && evt.button==0 && track.Contains(evt.mousePosition))
                GUIUtility.hotControl=capture=id;
            if(GUIUtility.hotControl!=id)return;
            if(evt.type==EventType.MouseDown || evt.type==EventType.MouseDrag || evt.type==EventType.MouseUp)
            {
                Seek((evt.mousePosition.x-track.x)/track.width);
                if(evt.type==EventType.MouseUp)GUIUtility.hotControl=capture=0;
                evt.Use();
            }
        }

        void CameraInput(Rect r)
        {
            var e=Event.current;
            int id=GUIUtility.GetControlID(FocusType.Passive);
            if(e.type==EventType.ScrollWheel && r.Contains(e.mousePosition))
            {
                Zoom=Mathf.Clamp(Zoom*Mathf.Exp(-e.delta.y*.08f),.78f,1.7f);
                dirty=true;e.Use();
            }
            if(e.type==EventType.MouseDown && r.Contains(e.mousePosition))
            {
                GUIUtility.hotControl=capture=id;e.Use();
            }
            if(GUIUtility.hotControl!=id)return;
            if(e.type==EventType.MouseDrag)
            {
                Orbit+=new Vector2(e.delta.x,-e.delta.y)*.42f;
                Orbit.x=Mathf.Clamp(Orbit.x,-60,60);
                Orbit.y=Mathf.Clamp(Orbit.y,-48,48);
                dirty=true;e.Use();
            }
            if(e.type==EventType.MouseUp){GUIUtility.hotControl=capture=0;e.Use();}
        }

        void Panel(Rect rect,int i)
        {
            GUI.DrawTexture(rect,Rig.Views[i]);
            GUI.BeginGroup(rect);
            Text(new Rect(13,6,162,26),i==0?"正常参考":"示例  /  "+Cases[Sample],i==0?Mint:Gold,main);
            Text(new Rect(rect.width-77,rect.height-28,76,23),"随架自转",Faint);
            GUI.EndGroup();
            CameraInput(rect);
        }

        internal bool Draw(float w,float h)
        {
            Styles();
            if(Event.current.type==EventType.Repaint)Render();
            Text(new Rect(0,0,214,34),"轴承运转演示",White,title);
            Text(new Rect(165,1,470,32),"独立教学  /  运动示意     与本题及台架信号无关",Faint);
            if(Button(w-223,0,107,"纵切",!Cross))Plane(false);
            if(Button(w-111,0,111,"横切",Cross))Plane(true);
            for(int i=0;i<4;i++)
                if(Button(i*123,43,118,Cases[i],Sample==i))Choose(i);
            Text(new Rect(527,44,548,30),"两侧同步    拖动画面旋转  ·  滚轮缩放  ·  青色为跟踪滚子",Faint);
            var half=(w-10)/2;
            Panel(new Rect(0,84,half,337),0);
            Panel(new Rect(half+10,84,half,337),1);
            Text(new Rect(0,427,736,31),Notes[Sample],White,main);
            Text(new Rect(w-301,429,302,27),Axes?"黄色虚线  正常轴线     青色实线  实际轴线":"端面黄线表示自转方向",Gold);
            Timeline(w);
            Text(new Rect(0,492,345,22),$"公转  {360*Time:000.0}°     内圈  {720*Time%360:000.0}°     随架自转  {2160*Time%360:000.0}°",Mint);
            Text(new Rect(365,492,455,22),Sample==0?"正常参考无冲击标记":"黄色短线为跟踪滚子的模拟接触时刻",Gold);
            Text(new Rect(w-228,492,230,22),"相对速度  /  1× 时每圈 12 秒",Faint);
            if(Button(0,534,84,Playing?"暂停":"播放",!Playing))Playing=!Playing;
            if(Button(90,534,85,"单步  +3°"))Step();
            if(Button(181,534,72,"复位")){Seek(0);Plane(Cross);}
            if(Button(277,534,72,"0.25×",Rate==0))Rate=0;
            if(Button(355,534,72,"0.5×",Rate==1))Rate=1;
            if(Button(433,534,72,"1×",Rate==2))Rate=2;
            if(Button(536,534,145,Axes?"隐藏正常轴线":"显示正常轴线",Axes)){Axes=!Axes;dirty=true;}
            if(Button(687,534,110,"复位视角"))Plane(Cross);
            return Button(w-202,534,202,"返回装配剖面   [Esc]");
        }

        public void Dispose()
        {
            if(capture!=0 && GUIUtility.hotControl==capture) GUIUtility.hotControl=0;
            Rig.Dispose();
        }
    }
}
