using System;
using System.Collections;
using UnityEngine;

namespace Zhixing.Workshop
{
    [Serializable]
    public sealed class PracticeMark
    {
        public string part;
        public int piece;
        public float x,y,z;
        public Vector3 Point=>new Vector3(x,y,z);
    }

    [Serializable]
    public sealed class PracticeState
    {
        internal static readonly string[] Ids={"outer","inner","rollers","cage","bolt","cover"};
        public string protocol,phase,last_id;
        public int version;
        public string[] tray;
        public PracticeMark[] marks;
        public bool assisted;
        public bool Has(int index)=>tray!=null && index>=0 && index<6 && Array.IndexOf(tray,Ids[index])>=0;
        public bool Active=>protocol=="tools-v1" && phase!="left" && phase!="done";
        public int Next
        {
            get
            {
                if(phase=="bolt")return 4;
                if(phase=="cover")return 5;
                if(phase=="restore")
                {
                    for(int i=3;i>=0;i--) if(Has(i))return i;
                    return Has(5)?5:4;
                }
                return -1;
            }
        }
    }

    static partial class ScenarioClient
    {
        [Serializable]
        internal sealed class ExerciseRequest : ReviewRequest
        {
            public string inspection_id,client_id,method,op,part,target,tool;
            public int expected_version,piece;
            public float x,y,z;
        }
        internal static IEnumerator Practice(ScenarioSlot slot, ExerciseRequest req,
            Action<ReviewSnapshot> done,Action<string> failed)
            =>PostReview("practice",slot,req,done,failed);
    }

    public partial class InspectionReview
    {
        PracticeState Board=>Snapshot?.practice;
        internal bool InPractice=>Board?.Active==true;
        internal int practiceFocus=-1;
        internal bool assist, socket=true, lightOn, grease, pin;
        bool leavePrompt,needsSync;
        internal string hint;
        int picked=-1, destination=-1;
        bool choseGoal;
        internal void Practice(string op,int part=-1,int target=-1,Vector3 point=default)
        {
            if(IsBusy || Lesson!=null || Snapshot==null || Snapshot.Revealed)return;
            string token=part<0?"desk":PracticeState.Ids[part];
            var req=new ScenarioClient.ExerciseRequest{
                session_id=session.session_id,position=slot.position,inspection_id=Snapshot.inspection_id,
                client_id=Guid.NewGuid().ToString("N"),expected_version=Board?.version??0,
                method=assist?"assist":"drag",op=op,part=token,
                target=target>=0?PracticeState.Ids[target]:op=="fit"?"home":token,
                tool=socket?"socket":"glove",piece=part==2?preview.RollerIndex:0,x=point.x,y=point.y,z=point.z
            };
            IsBusy=true;
            StartCoroutine(CommitPractice(req,generation));
        }

        IEnumerator CommitPractice(ScenarioClient.ExerciseRequest req,int attempt)
        {
            ReviewSnapshot next=null;
            string message=null;
            if(req!=null)
                yield return ScenarioClient.Practice(slot,req,v=>next=v,e=>message=e);
            if(attempt!=generation)yield break;
            // Resolve a missing acknowledgement or stale version by reading the authoritative box.
            if(next==null)
                yield return ScenarioClient.OpenReview(session,slot,v=>next=v,e=>message=e);
            if(attempt!=generation)yield break;
            IsBusy=false;
            if(next==null || next.inspection_id!=Snapshot.inspection_id)
            {
                needsSync=true;
                Error=hint=message??"场次已失效，请退出并新建场次。";
                yield break;
            }
            needsSync=false;
            bool accepted=req!=null && next.practice?.last_id==req.client_id;
            if(accepted && req.op=="inspect") practiceFocus=Array.IndexOf(PracticeState.Ids,req.part);
            if(accepted && req.op=="mark")pin=false;
            if(accepted && req.op=="start")socket=true;
            if(accepted && (req.op=="take" || req.op=="fit"))GetComponent<DepotAudio>()?.Click(req.op=="take" && req.part=="cover");
            Snapshot=next;
            if(!InPractice || Board.phase!="parts" || !Board.Has(practiceFocus))practiceFocus=-1;
            CancelPointer();
            leavePrompt=false;
            picked=destination=-1;choseGoal=false;
            Error=null;
            hint=accepted?null:message;
            if(!InPractice)
            {
                if(!accepted)Error=message;
                preview.EndBoard();
                ClearPractice();
                preview.Apply(Snapshot,-1);
                yield break;
            }
            SyncBoard();
        }

        void SyncBoard()
        {
            selected=practiceFocus;
            if(preview.Healthy)preview.Compare(false,Snapshot,selected);
            preview.BeginBoard(Board,sourceBox,Snapshot,selected);
            if(tool!=0 && selected<0)ShowTool(0);
        }

        void ClearPractice()
        {
            CancelPointer();
            practiceFocus=picked=destination=selected=-1;
            assist=lightOn=grease=pin=leavePrompt=choseGoal=needsSync=false;
            socket=true;
            hint=null;
            tool=0;lens=false;
            ReleaseArt();
        }

        internal void LookAtPart(int i)
        {
            if(IsBusy || !InPractice || Board.phase!="parts" || !Board.Has(i) || i>=4)return;
            if(!Snapshot.HasStep(Steps[i])) Practice("inspect",i);
            else { practiceFocus=i;SyncBoard(); }
        }

        internal void BackToTray()
        {
            practiceFocus=-1;
            ShowTool(0);
            lightOn=grease=pin=false;
            hint=null;
            SyncBoard();
        }

        internal bool CancelPracticeAction()
        {
            if(!InPractice)return false;
            if(leavePrompt){leavePrompt=false;return true;}
            if(drag>=0 || picked>=0 || pin || orbiting)
            {
                CancelPointer();
                picked=destination=-1;choseGoal=pin=false;
                hint="已取消，保留最后一次确认的位置。";
                return true;
            }
            if(practiceFocus>=0 && !IsBusy){BackToTray();return true;}
            return false;
        }

        internal void OnApplicationFocus(bool value)
        {
            if(!value && InPractice)
            {
                CancelPointer();
                picked=destination=-1;choseGoal=pin=false;
                hint="已取消未确认的拖动。";
            }
        }
    }
}
