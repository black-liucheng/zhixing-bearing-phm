using UnityEngine;
using System;
using Object=UnityEngine.Object;

namespace Zhixing.Workshop
{
    public partial class InspectionReview
    {
        static readonly string[] Captions={"外圈","内圈","滚子","保持架","紧固件","外罩"};
        static readonly Color Dark=new Color32(14,29,36,255),CardBase=new Color32(21,51,57,255),
            White=new Color32(231,242,240,255),Gold=new Color32(255,196,86,255);
        static readonly Rect Stage=new Rect(0,87,620,414), Model=new Rect(34,87,552,414);
        static readonly Vector2 Hub=Model.center;
        GUIStyle inkSmall,inkMain,inkTitle,buttonActive;
        readonly RenderTexture[] stamps=new RenderTexture[5];
        Material painter;
        internal int drag=-1;
        int captureId;
        bool orbiting;
        Vector2 cursor,anchor;
        float turn;
        bool Mounting=>Board.phase=="restore";
        bool Looking=>practiceFocus>=0;
        bool InCut=>Board.phase=="section" || Board.phase=="viewed";
        bool HasLook(int i)=>i<4 && Snapshot.HasStep(Steps[i]);
        internal static Rect Cell(int i)
        {
            int k=(i+2)%6;
            return new Rect(638+222*(k%2),122+95*(k/2),215,88);
        }
        internal static Vector2 Seat(int i)=>i>=4?Hub:Hub+new Vector2((i%2==0?-1:1)*105.53f,(i<2?-1:1)*89.3f);
        void ReleaseArt()
        {
            if(painter)Object.Destroy(painter);
            for(int i=0;i<stamps.Length;i++) if(stamps[i])
            {
                stamps[i].Release();Object.Destroy(stamps[i]);stamps[i]=null;
            }
        }
        Texture Art(int kind,float amount=0)
        {
            int at=amount>0?4:kind;
            if(Event.current.type!=EventType.Repaint)return null;
            if(!stamps[at] || at==4)
            {
                if(!painter)painter=new Material(Resources.Load<Shader>("PracticeArt"));
                if(!stamps[at])stamps[at]=new RenderTexture(160,160,0);
                painter.SetFloat("_Kind",kind);
                painter.SetFloat("_Turn",amount);
                var old=RenderTexture.active;bool gamma=GL.sRGBWrite;
                try {GL.sRGBWrite=stamps[at].sRGB;Graphics.Blit(Texture2D.whiteTexture,stamps[at],painter);}
                finally {GL.sRGBWrite=gamma;RenderTexture.active=old;}
            }
            return stamps[at];
        }
        void Icon(Rect r,int i)
        {
            var tex=i<4?preview.Icon(i):Art(i-2);
            if(tex)GUI.DrawTexture(r,tex,ScaleMode.ScaleToFit);
            else if(i<4 && !Exposed)TextAt(r,"0"+(i+1),Border,inkTitle);
        }
        void TextAt(Rect r,string text,Color color,GUIStyle font=null)
        {
            var st=font??inkSmall;
            st.normal.textColor=color;
            GUI.Label(r,text,st);
        }
        bool Btn(float x,float y,float w,string text,bool active=false)
            =>GUI.Button(new Rect(x,y,w,32),text,active?buttonActive:GUI.skin.button);
        void Frame(Rect r,Color c,float d=2)
        {
            Fill(new Rect(r.x,r.y,r.width,d),c); Fill(new Rect(r.x,r.yMax-d,r.width,d),c);
            Fill(new Rect(r.x,r.y,d,r.height),c); Fill(new Rect(r.xMax-d,r.y,d,r.height),c);
        }
        void Target(Vector2 p,float size,Color c)
        {
            for(int i=0;i<4;i++)
            {
                float sx=(i%2==0?1:-1),sy=(i<2?1:-1);
                Fill(new Rect(p.x+sx*size-(sx>0?12:0),p.y+sy*size,14,2),c);
                Fill(new Rect(p.x+sx*size,p.y+sy*size-(sy>0?12:0),2,14),c);
            }
        }

        string Guide()
        {
            if(IsBusy)return "正在核对箱号与位置…";
            if(!string.IsNullOrEmpty(hint))return hint;
            if(Looking)return pin?"点击零件表面标注可疑区域，每件保留一个标记。":"拖动旋转，滚轮放大。开灯后移动鼠标照亮局部。油脂仅为示意。";
            if(assist && picked>=0)return choseGoal?"确认所选位置，或点取消重新选择。":"已选"+Captions[picked]+(Mounting?"，点中央装配框。":"，点右侧同名槽。");
            switch(Board.phase)
            {
                case "bolt":return assist?"选套筒，点中央紧固件，再点同名槽并确认。":"选套筒，按住中央紧固件向右拖转，进度满后松手入盘。";
                case "cover":return assist?"选手套，点外罩和同名槽，再确认。":"换手套，从中央端盖拖到右侧「外罩」槽。";
                case "section":return "拖动旋转、滚轮缩放。观察后点「完成剖面观察」。";
                case "viewed":return "剖面已观察。展开前可看运转，取件时演示自动锁定。";
                case "parts":return InspectedCount()==4 && Board.tray.Length==6?"检查完成。记录依据后按提示复装。":
                    (assist?"选手套，点零件、对应槽并确认。":"用手套把零件拖到同名槽。")+"点已入盘的零件查看，四件都要检查。";
                default:return "下一件  "+Captions[Board.Next]+(Board.Next==4?"  ·  换套筒。":"  ·  选手套。")+
                    (assist?"点槽位、装配框并确认。":"从右侧托盘拖到中央装配框。");
            }
        }
        void DrawPractice(Action close)
        {
            if(inkSmall==null)
            {
                inkSmall=new GUIStyle(small){alignment=TextAnchor.MiddleLeft,fontSize=14};
                inkMain=new GUIStyle(inkSmall){fontSize=16,fontStyle=FontStyle.Bold};
                inkTitle=new GUIStyle(inkMain){fontSize=21};
                buttonActive=new GUIStyle(GUI.skin.button){fontStyle=FontStyle.Bold};
                buttonActive.normal.background=GUI.skin.button.onNormal.background;
                buttonActive.normal.textColor=Accent;
            }
            TextAt(new Rect(0,0,380,33),"工具与复装    /    "+slot.position,White,inkTitle);
            TextAt(new Rect(270,0,470,33),"虚拟教学    ·    练习单独记录    ·    不用于现场作业",Muted);
            TextAt(new Rect(849,0,225,33),$"拆检  {Snapshot.steps_completed.Length} / 8     已查分件  {InspectedCount()} / 4",Accent);
            Fill(new Rect(0,37,1076,1),Border);
            var enabled=GUI.enabled;
            GUI.enabled=enabled && !IsBusy && !needsSync && !leavePrompt;
            if(Looking)DrawMagnified();
            else
            {
                if(InCut)DrawCut();
                else DrawStage();
                DrawCells();
            }
            GUI.enabled=enabled && !IsBusy && !leavePrompt;
            string text=Guide();
            TextAt(new Rect(1,504,1064,31),text.Length>65?text.Substring(0,65):text,
                string.IsNullOrEmpty(hint)?White:Gold);
            if(needsSync)
            {
                if(Btn(0,543,178,"重新同步"))
                {
                    IsBusy=true;StartCoroutine(CommitPractice(null,generation));
                }
            }
            else if(Looking)
            {
                if(Btn(0,543,150,"返回零件托盘",true))BackToTray();
                if(Btn(163,543,117,"复位视角"))preview.ResetView();
                if(Btn(295,543,158,"撤销本件放置")) Practice("undo",practiceFocus);
            }
            else
            {
                if(!InCut && Btn(0,543,100,"取消操作"))CancelPracticeAction();
                if(assist && !InCut && Btn(111,543,144,"确认操作",true))ConfirmPick();
                if(InCut && Btn(0,543,175,"完成剖面观察",Board.phase=="section"))Practice("section");
                if(InCut && Btn(183,543,164,"展开取件",Board.phase=="viewed"))Practice("expand");
                if(Board.phase=="parts" && Btn(275,543,198,"记录依据并开始复装",true))Practice("record");
                if(!InCut && Btn(490,543,131,"核对合盖"))CheckCover();
            }
            if(Btn(735,543,170,"退出练习，回普通流程")) { CancelPointer();leavePrompt=true; }
            if(Btn(914,543,161,"保留进度，回终端"))close();
            GUI.enabled=enabled;
            if(leavePrompt)
            {
                Fill(new Rect(0,0,1076,587),new Color(0,0,0,.76f));
                Fill(new Rect(246,196,584,180),CardBase);
                TextAt(new Rect(278,209,500,37),"结束本箱的工具练习？",Gold,inkTitle);
                TextAt(new Rect(278,249,541,48),"保留已完成的八步记录。本箱不能再重开练习，换箱请选「回终端」。",White);
                if(Btn(278,312,235,"继续练习",true))leavePrompt=false;
                if(Btn(535,312,260,"确认退出，继续普通拆检"))Practice("leave");
            }
        }

        internal void CheckCover()
        {
            hint=Mounting && Board.Next==5?"外罩可以归位了，请从托盘放回。":
                Mounting && Board.Next==4?"外罩已归位，请装回紧固件。":
                Mounting?"暂不能合盖，先归位"+Captions[Board.Next]+"。":"暂不能合盖，请先检查四件并记录依据。";
        }

        void DrawCells()
        {
            TextAt(new Rect(638,87,246,29),slot.position+"    /    零件托盘",White,inkMain);
            TextAt(new Rect(907,87,169,29),$"在盘  {Board.tray.Length} / 6    ·    仅本箱",Accent);
            for(int i=0;i<6;i++)
            {
                Rect r=Cell(i);
                bool stored=Board.Has(i),next=Board.Next==i;
                bool over=drag>=0 && !Mounting && r.Contains(cursor);
                bool highlight=over || destination==i || picked==i || next;
                Fill(r,stored?Dark:CardBase);
                if(highlight)Frame(r,over && drag!=i?Gold:next?Gold:Accent);
                var old=GUI.color;
                if(!stored)GUI.color=new Color(1,1,1,.44f);
                Icon(new Rect(r.x+8,r.y+10,86,68),i);
                GUI.color=old;
                TextAt(new Rect(r.x+98,r.y+9,114,31),Captions[i],stored?White:Muted,inkMain);
                bool marked=Board.marks!=null && Array.Exists(Board.marks,m=>m.part==PracticeState.Ids[i]);
                string status=Mounting?(stored?next?"下一件":"待归位":"已归位"):
                    stored?(i>=4?"已入盘":HasLook(i)?marked?"已查 · 有标注":"已查 · 再看":"点此检查"):"空槽";
                TextAt(new Rect(r.x+98,r.y+43,115,28),status,next?Gold:stored?Accent:Muted);
            }
            Fill(new Rect(638,411,437,90),CardBase);
            TextAt(new Rect(652,417,420,32),Mounting?"归位顺序   /   教学模型":InCut?"观察装配关系":"操作提示",Gold,inkMain);
            TextAt(new Rect(652,451,420,36),Mounting?"保持架 → 滚子 → 内圈 → 外圈 → 外罩 → 紧固件":
                InCut?"先观察，再展开。外壳和密封结构固定展示。":"只取带框零件。点入盘分件可查看图谱、标注和撤销。",White);
            if(!InCut && drag>=0)
            {
                bool ratchet=drag==4 && !Mounting;
                Vector2 p=ratchet?Hub:cursor;
                var hand=Art(ratchet?0:1,Mathf.Max(.01f,ratchet?turn:1));
                if(!ratchet)
                {
                    var box=new Rect(p.x-52,p.y-37,104,74);
                    Fill(box,Dark);Frame(box,Gold);Icon(new Rect(p.x-44,p.y-31,88,62),drag);
                }
                if(hand)GUI.DrawTexture(ratchet?new Rect(p.x-117,p.y-117,234,234):new Rect(p.x+4,p.y-9,80,80),hand);
            }
        }

        void DrawStage()
        {
            if(Btn(0,45,138,"套筒",socket)){socket=true;hint=null;}
            if(Btn(146,45,138,"防护手套",!socket)){socket=false;hint=null;}
            if(Btn(321,45,130,"拖拽",!assist))SetMethod(false);
            if(Btn(460,45,160,"点按辅助",assist))SetMethod(true);
            TextAt(new Rect(638,45,437,32),Mounting?"复装    /    下一件   "+Captions[Board.Next]:
                Board.phase=="parts"?"取件与检查   /   四个分件":"开盖   /   "+Captions[Board.Next],Gold,inkMain);
            Fill(Stage,Dark);
            if(preview.Image)GUI.DrawTexture(Model,preview.Image);
            if(Board.phase=="cover" || (Mounting && Board.Next==4))
            {
                var recess=Art(2);
                var shade=GUI.color;
                GUI.color=new Color(.20f,.24f,.27f,1);
                if(recess)GUI.DrawTexture(new Rect(Hub.x-24,Hub.y-24,48,48),recess);
                GUI.color=shade;
            }
            if(Mounting)
            {
                Target(Hub,Board.Next==4?34:144,Gold);
                if(Board.tray.Length==6)TextAt(new Rect(Hub.x-62,Hub.y-16,172,32),"放到这里归位",Gold,inkMain);
                TextAt(new Rect(19,92,320,29),"装配位置   /   "+slot.position,Muted);
            }
            else if(Board.phase=="parts")
            {
                if(Board.tray.Length==6)
                {
                    TextAt(new Rect(29,112,505,36),"分件清点    /    "+slot.position,White,inkTitle);
                    TextAt(new Rect(29,154,540,30),"四个分件均已入盘。点击右侧缩略图，核对检查内容。",Muted);
                    for(int i=0;i<4;i++)
                    {
                        float y=205+i*62;
                        Fill(new Rect(29,y,555,55),CardBase);
                        Icon(new Rect(39,y+4,64,47),i);
                        TextAt(new Rect(120,y+8,83,37),Captions[i],White,inkMain);
                        TextAt(new Rect(202,y+8,252,37),PartChecks[i],Muted);
                        TextAt(new Rect(483,y+8,92,37),HasLook(i)?"已查看":"待查看",HasLook(i)?Accent:Gold);
                    }
                }
                else
                for(int i=0;i<4;i++)
                {
                    var p=Seat(i);
                    if(!Board.Has(i))
                    {
                        Target(p,83,picked==i?Gold:Accent);
                        TextAt(new Rect(p.x-81,p.y-81,100,25),Captions[i],White);
                    }
                    else TextAt(new Rect(p.x-49,p.y-13,137,26),Captions[i]+"  ·  在盘",Muted);
                }
            }
            else
            {
                bool bolt=Board.phase=="bolt";
                Target(Hub,bolt?34:99,Gold);
                TextAt(new Rect(18,93,350,30),bolt?"教学紧固件    /    中央六角":"外罩    /    可取出",Gold,inkMain);
                if(bolt)
                {
                    Fill(new Rect(120,457,380,6),Border);
                    Fill(new Rect(120,457,380*turn,6),Gold);
                    TextAt(new Rect(244,466,185,28),$"拖转进度   {turn:P0}",White);
                }
            }
            PointerInput();
        }

        void DrawCut()
        {
            if(Btn(0,45,105,"纵切",!preview.IsTransverse))ShowSectionPlane(false);
            if(Btn(111,45,105,"横切",preview.IsTransverse))ShowSectionPlane(true);
            if(Btn(222,45,127,showSectionAxis?"隐藏轴线":"显示轴线",showSectionAxis))ToggleSectionAxis();
            if(Btn(355,45,115,"复位视角"))preview.ResetView();
            if(MotionEnabled && Btn(476,45,144,"运转演示"))StartLesson();
            Fill(Stage,Dark);
            GUI.DrawTexture(Model,preview.Image);
            if(showSectionAxis && Event.current.type==EventType.Repaint)DrawSectionAxis(Model);
            if(GUI.enabled)HandleViewport(Model);
        }
    }
}
