using UnityEngine;
using Zhixing.Model;
using Object=UnityEngine.Object;

namespace Zhixing.Workshop
{
    public sealed partial class BearingReviewView
    {
        PracticeState bench;
        Vector3 capPoint;
        readonly RenderTexture[] icons=new RenderTexture[4];
        RenderTexture lit;
        Material lamp;
        internal Texture Icon(int i)=>icons[i];

        internal void BeginBoard(PracticeState state,AxleBoxPart box,ReviewSnapshot review,int focus)
        {
            bool keep=focus>=0 && focus==focusedPart;
            bench=null;
            if(!keep){Focus(-1);ResetView();}
            Apply(review,focus);
            if(camera && exposed && icons[0]==null)
            {
                for(int j=0;j<4;j++)
                {
                    Focus(j);
                    icons[j]=new RenderTexture(160,120,0);
                    var old=RenderTexture.active;
                    Graphics.Blit(target,icons[j]);
                    RenderTexture.active=old;
                }
                Focus(-1);
            }
            capPoint=box.bodyRenderer.bounds.center+Vector3.down*50f+axle*.246f;
            bench=state;
            Focus(focus);
            Render();
        }

        internal void EndBoard()
        {
            bench=null;
            Focus(-1);
            ResetView();
            AimCamera();
            DisposeBoard();
        }

        internal Texture Lit(Vector2 mouse,bool light,bool film)
        {
            if(!target || (!light && !film))return target;
            if(!lit)
            {
                lit=new RenderTexture(target.width,target.height,0);
                lamp=new Material(Resources.Load<Shader>("PracticeLight"));
            }
            if(Event.current.type==EventType.Repaint)
            {
                lamp.SetVector("_Spot",new Vector4(mouse.x,1-mouse.y,light?1:0,film?1:0));
                var old=RenderTexture.active;
                bool write=GL.sRGBWrite;
                try { GL.sRGBWrite=lit.sRGB; Graphics.Blit(target,lit,lamp); }
                finally { RenderTexture.active=old; GL.sRGBWrite=write; }
            }
            return lit;
        }

        Renderer TargetPart=>renderers[focusedPart][focusedPart==2?rollerIndex:0];
        // Intersect only the displayed mesh. Mark data is normalized in that part's own frame.
        internal bool SurfacePoint(Vector2 uv,out Vector3 mark)
        {
            mark=default;
            if(!camera || focusedPart<0)return false;
            var ray=camera.ViewportPointToRay(new Vector3(uv.x,1-uv.y));
            var r=TargetPart;
            Mesh mesh=r.GetComponent<MeshFilter>().sharedMesh;
            var m=r.transform.worldToLocalMatrix;
            var origin=m.MultiplyPoint3x4(ray.origin);
            var dir=m.MultiplyVector(ray.direction).normalized;
            var v=mesh.vertices;var idx=mesh.triangles;
            float best=float.PositiveInfinity;
            for(int i=0;i<idx.Length;i+=3)
            {
                Vector3 a=v[idx[i]],b=v[idx[i+1]]-a,c=v[idx[i+2]]-a;
                Vector3 h=Vector3.Cross(dir,c);
                float det=Vector3.Dot(b,h);
                if(Mathf.Abs(det)<1e-12f)continue;
                Vector3 s=origin-a;
                float u=Vector3.Dot(s,h)/det;
                if(u<0||u>1)continue;
                var q=Vector3.Cross(s,b);
                float w=Vector3.Dot(dir,q)/det;
                if(w<0 || u+w>1)continue;
                float d=Vector3.Dot(c,q)/det;
                if(d>0 && d<best)best=d;
            }
            if(float.IsInfinity(best))return false;
            mark=(origin+dir*best-mesh.bounds.center)/mesh.bounds.size.magnitude;
            return true;
        }

        internal bool Locate(PracticeMark mark,out Vector2 uv)
        {
            uv=default;
            if(!camera || focusedPart<0 || (focusedPart==2 && mark.piece!=rollerIndex))return false;
            var r=TargetPart;
            var b=r.GetComponent<MeshFilter>().sharedMesh.bounds;
            var p=camera.WorldToViewportPoint(r.transform.TransformPoint(b.center+mark.Point*b.size.magnitude));
            uv=new Vector2(p.x,1-p.y);
            return p.x>.02f && p.x<.98f && p.y>.02f && p.y<.98f;
        }

        void DisposeBoard()
        {
            if(lamp)Object.Destroy(lamp);
            if(lit){lit.Release();Object.Destroy(lit);lit=null;}
            for(int i=0;i<icons.Length;i++) if(icons[i])
            {
                icons[i].Release();Object.Destroy(icons[i]);icons[i]=null;
            }
        }
    }
}
