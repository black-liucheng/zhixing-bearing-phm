using UnityEngine;

namespace Zhixing.Workshop
{
    public partial class InspectionReview
    {
        internal void SetMethod(bool assisted)
        {
            assist=assisted;
            CancelPointer(); picked=destination=-1;choseGoal=false;hint=null;
        }

        void CancelPointer()
        {
            if(captureId!=0 && GUIUtility.hotControl==captureId)GUIUtility.hotControl=0;
            captureId=0;drag=-1;turn=0;orbiting=false;
        }

        static int SlotAt(Vector2 mouse)
        {
            for(int i=0;i<6;i++)
                if(Cell(i).Contains(mouse))return i;
            return -1;
        }

        int FromStage(Vector2 p)
        {
            if(Board.phase=="bolt" || Board.phase=="cover")
                return Vector2.Distance(p,Hub)<(Board.Next==4?43:102)?Board.Next:-1;
            if(Board.phase!="parts")return -1;
            for(int i=0;i<4;i++)
                if(!Board.Has(i) && Vector2.Distance(p,Seat(i))<86)return i;
            return -1;
        }

        internal void PressAt(Vector2 p)
        {
            if(IsBusy || !InPractice || InCut || Looking || needsSync || leavePrompt)return;
            hint=null;
            int cell=SlotAt(p);
            if(assist && picked>=0 && ((Mounting && Stage.Contains(p)) || (!Mounting && cell>=0)))
            {
                destination=cell;
                choseGoal=!Mounting || Vector2.Distance(p,Hub)<155;
                if(!choseGoal)hint="请点中央装配框。";
                return;
            }
            if(!Mounting && cell>=0)
            {
                if(Board.Has(cell) && cell<4)LookAtPart(cell);
                else hint=Board.Has(cell)?"该件已入盘。":"先从左侧取出对应零件。";
                return;
            }
            int part=Mounting?cell:FromStage(p);
            if(part<0 || (Mounting && !Board.Has(part)))
            {
                hint=Mounting?"请从右侧托盘选择尚未归位的零件。":"这里是固定区域，请选择带框的目标。";
                return;
            }
            if(Mounting && part!=Board.Next){hint="顺序不符，请先归位"+Captions[Board.Next]+"。";return;}
            if(socket!=(part==4))
            {
                hint=part==4?"工具不匹配，中央紧固件请用套筒。":"工具不匹配，取放"+Captions[part]+"请选防护手套。";
                return;
            }
            if(assist){picked=part;destination=-1;choseGoal=false;return;}
            drag=part;anchor=cursor=p;turn=0;
        }

        internal void MoveTo(Vector2 p)
        {
            if(drag<0)return;
            cursor=p;
            if(drag==4 && !Mounting)
            {
                turn=Mathf.Clamp01((p.x-anchor.x)/158);
                hint=turn>=1?"套筒已转到位，松手放入紧固件槽。":"保持按住，向右拖转。";
            }
            else if(Mounting && Vector2.Distance(p,Hub)<76)cursor=Hub;
            else if(!Mounting && Vector2.Distance(p,Cell(drag).center)<67)cursor=Cell(drag).center;
        }

        internal void ReleaseAt(Vector2 p)
        {
            if(drag<0)return;
            MoveTo(p);
            int part=drag,goal=SlotAt(cursor);
            bool hit=Vector2.Distance(cursor,Hub)<155;
            float progress=turn;
            CancelPointer();
            if(part==4 && !Mounting)
            {
                if(progress<1){hint="提前松手，紧固件已回到起点。请按住向右拖满进度。";return;}
                goal=4;
            }
            Transfer(part,goal,hit);
        }
        internal void ConfirmPick()
        {
            if(!choseGoal || picked<0){hint="请先选中零件与目标位置，再确认。";return;}
            Transfer(picked,destination,true);
        }
        void Transfer(int part,int goal,bool hit)
        {
            if(Mounting && !hit || !Mounting && goal<0)
            {
                hint="未放到目标位置，已返回原处。";return;
            }
            if(!Mounting && part!=goal)
            {
                hint="槽位不匹配，"+Captions[part]+"应放进同名槽。请重新放置。";
                destination=-1;choseGoal=false;return;
            }
            Practice(Mounting?"fit":"take",part,goal);
        }

        void PointerInput()
        {
            var e=Event.current;
            int id=GUIUtility.GetControlID(FocusType.Passive);
            if(!GUI.enabled || IsBusy)return;
            if(e.type==EventType.MouseDown && e.button==0 &&
                (Stage.Contains(e.mousePosition) || SlotAt(e.mousePosition)>=0))
            {
                PressAt(e.mousePosition);
                if(drag>=0)GUIUtility.hotControl=captureId=id;
                e.Use();
            }
            else if(captureId==id && GUIUtility.hotControl==id)
            {
                if(e.type==EventType.MouseDrag){MoveTo(e.mousePosition);e.Use();}
                else if(e.type==EventType.MouseUp){ReleaseAt(e.mousePosition);e.Use();}
            }
        }

        internal bool SaveMark(Vector2 uv)
        {
            if(!preview.SurfacePoint(uv,out var point))
            {
                hint="未点中零件表面，请在金属表面重新点选。";return false;
            }
            Practice("mark",practiceFocus,-1,point);
            return true;
        }

        internal void RotateTrayPart(Vector2 delta)=>preview.RotatePart(practiceFocus,delta);
        internal void ZoomTrayPart(float delta)=>preview.AdjustZoom(delta);

        void DrawMagnified()
        {
            if(Btn(0,45,113,"局部照明",lightOn))lightOn=!lightOn;
            if(Btn(119,45,113,"油脂示意",grease))grease=!grease;
            if(Btn(238,45,124,pin?"取消标注":"标注可疑点",pin)){pin=!pin;hint=null;}
            if(Btn(368,45,63,"放大"))preview.AdjustZoom(-2);
            if(Btn(437,45,63,"缩小"))preview.AdjustZoom(2);
            if(Btn(506,45,114,"局部镜 2×",lens))lens=!lens;
            TextAt(new Rect(638,44,427,33),Captions[practiceFocus]+"   /   "+slot.position+"    已查看",Accent,inkMain);
            Fill(Stage,Dark);
            var e=Event.current;
            Vector2 uv=Model.Contains(e.mousePosition)?new Vector2((e.mousePosition.x-Model.x)/Model.width,
                (e.mousePosition.y-Model.y)/Model.height):new Vector2(.5f,.5f);
            GUI.DrawTexture(Model,preview.Lit(uv,lightOn,grease));
            if(Board.marks!=null)
                foreach(var mark in Board.marks)
                    if(mark.part==PracticeState.Ids[practiceFocus] && preview.Locate(mark,out var pt))
                        Target(Model.position+Vector2.Scale(Model.size,pt),11,Gold);
            Lens(Model);
            if(grease)TextAt(new Rect(13,94,400,28),"油脂分布示意   ·   不参与判断",Gold);
            if(practiceFocus==2 && Btn(415,461,187,preview.RollerIndex==0?"查看其余滚子":"返回参考滚子"))
                preview.ChangeRoller(1);
            int id=GUIUtility.GetControlID(FocusType.Passive);
            if(GUI.enabled)
            {
                if(e.type==EventType.MouseDown && Model.Contains(e.mousePosition))
                {
                    if(pin && e.button==0)SaveMark(uv);
                    else {orbiting=true;GUIUtility.hotControl=captureId=id;}
                    e.Use();
                }
                else if(orbiting && GUIUtility.hotControl==id)
                {
                    if(e.type==EventType.MouseDrag){RotateTrayPart(e.delta);e.Use();}
                    if(e.type==EventType.MouseUp){CancelPointer();e.Use();}
                }
                if(e.type==EventType.ScrollWheel && Model.Contains(e.mousePosition)){ZoomTrayPart(e.delta.y);e.Use();}
            }
            Fill(new Rect(638,87,437,414),CardBase);
            TextAt(new Rect(653,96,410,28),PartChecks[practiceFocus],White,inkMain);
            TextAt(new Rect(653,128,410,25),"当前轴箱波形    /    CWRU   "+(slot.synthetic?"加噪派生":"原始记录")+"   "+slot.sampling_rate+" Hz",Muted);
            if(Btn(653,166,194,"时频图",tool==1))ShowTool(1);
            if(Btn(857,166,204,"包络谱",tool==2))ShowTool(2);
            if(tool>0)
            {
                if(charts.TryGetValue(practiceFocus,out var chart))
                {
                    chart.Draw(new Rect(651,211,410,223),tool==2,small);
                    if(Btn(652,451,160,"复位图谱"))chart.ResetRange();
                }
                else if(chartErrors.ContainsKey(practiceFocus))
                {
                    if(Btn(652,245,399,"图谱加载失败，点击重试")){chartErrors.Remove(practiceFocus);EnsureSignal();}
                }
                else TextAt(new Rect(653,242,400,30),"正在读取数据…",Muted);
            }
            else
            {
                TextAt(new Rect(653,226,414,34),"观察提示",Gold,inkMain);
                TextAt(new Rect(653,269,414,32),"拖动零件旋转，滚轮拉近。",White);
                TextAt(new Rect(653,304,414,32),"点击标注后，在可疑位置点一下。",White);
                TextAt(new Rect(653,339,414,32),"油脂为教学叠层，关闭后查看原始损伤。",Muted);
            }
        }
    }
}
