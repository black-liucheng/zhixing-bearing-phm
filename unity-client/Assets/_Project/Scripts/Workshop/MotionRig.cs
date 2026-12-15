using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    // The teaching assembly is never parented to an inspected object.
    internal sealed class MotionRig : IDisposable
    {
        readonly GameObject root = new GameObject("Motion / independent exhibit");
        readonly List<Object> owned = new List<Object>();
        readonly Transform[] rollers = new Transform[20];
        readonly Vector3[] seats = new Vector3[20];
        readonly Renderer[] shell = new Renderer[2], race = new Renderer[2];
        readonly Camera cam;
        readonly Material[] finishes = new Material[5];
        readonly Transform inner, carrier;
        internal readonly RenderTexture[] Views = new RenderTexture[2];
        readonly RenderTexture scene;
        readonly Material overlay;
        internal Vector3 Position => rollers[0].position;
        internal Vector3 Axis => rollers[0].right;
        internal Vector3 Stripe => rollers[0].forward;
        internal Vector3 InnerMark => inner.up;
        internal Vector3 OuterMark => race[0].transform.up;

        T Own<T>(T value) where T : Object { owned.Add(value); return value; }

        Renderer Attach(Mesh mesh, int style, string name, Transform parent=null)
        {
            var item=new GameObject(name);
            item.transform.SetParent(parent ? parent : root.transform,false);
            item.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=item.AddComponent<MeshRenderer>();
            r.sharedMaterial=finishes[style];
            r.shadowCastingMode=ShadowCastingMode.Off;
            return r;
        }

        public MotionRig(AxleBoxPart source)
        {
            try
            {
                root.transform.position=new Vector3(0,-76,0);
                var shader=Resources.Load<Shader>("MotionMetal");
                if (!shader || !shader.isSupported) throw new InvalidOperationException("Motion shader");
                for(int i=0;i<finishes.Length;i++)
                {
                    var m=finishes[i]=Own(new Material(shader));
                    m.SetFloat("_Part",i);
                }
                var bearing=source.transform.Find("Bearing");
                var center=bearing.Find("Outer").GetComponent<Renderer>().bounds.center;
                ReadRollers(bearing.Find("Roller"),center,false);
                ReadRollers(bearing.Find("Rollers/Roller_0"),center,true);
                for(int i=0;i<20;i++)
                    if (!rollers[i]) throw new InvalidOperationException("Missing roller "+i);
                // Simplified race shoulders leave the two rows visible. Dimensions in metres.
                race[0]=Attach(Ring(.113f,.149f,.175f),0,"Outer, longitudinal");
                var plane=new Plane(Vector3.forward,root.transform.position);
                var half=Own(SectionMesh.Cut(race[0].GetComponent<MeshFilter>().sharedMesh,
                    race[0].transform,plane,root.transform.position));
                race[0].GetComponent<MeshFilter>().sharedMesh=half;
                race[0].sharedMaterials=new[]{finishes[0],finishes[0]};
                race[1]=Attach(Ring(.087f,.149f,.175f),0,"Outer, transverse");
                inner=Attach(Ring(.096f,.080f,.107f),1,"Inner").transform;
                carrier=new GameObject("Two-row cage").transform;
                carrier.SetParent(root.transform,false);
                var rail=Ring(.0015f,.119f,.137f);
                foreach(float x in new[]{-.088f,0f})
                    Attach(rail,4,"Cage ring",carrier).transform.localPosition=Vector3.right*x;
                var bridge=Ring(.084f,.122f,.135f,4f);
                for(int i=0;i<10;i++)
                    Attach(bridge,4,"Cage bridge",carrier).transform.localRotation=Turn(16+36*i);
                var cast=Resources.Load<Mesh>("CRH380_Cast");
                if (!cast)
                    cast = Ring(.113f, .112f, .125f);
                var glass=Own(new Material(Resources.Load<Shader>("BearingSectionSurface")));
                glass.SetColor("_Tint",BearingSection.Colors[0]);
                glass.SetFloat("_Opacity",.11f);
                glass.SetFloat("_DepthWrite",0);
                glass.renderQueue=(int)RenderQueue.Transparent;
                for(int i=0;i<2;i++)
                {
                    shell[i]=Attach(cast,0,"Cut housing");
                    var t=shell[i].transform;
                    t.localScale=new Vector3(1.04f,1.61f,1.61f);
                    var normal=i==0?Vector3.forward:Vector3.right;
                    var slice=Own(SectionMesh.Cut(cast,t,new Plane(normal,t.position),t.position));
                    shell[i].GetComponent<MeshFilter>().sharedMesh=slice;
                    shell[i].sharedMaterials=new[]{glass,glass};
                    Views[i]=Own(new RenderTexture(960,608,0){name="Motion view "+i});
                }
                scene=Own(new RenderTexture(960,608,24){antiAliasing=2,name="Motion source"});
                var hud=Resources.Load<Shader>("MotionOverlay");
                if(!hud || !hud.isSupported) throw new InvalidOperationException("Motion overlay");
                overlay=Own(new Material(hud));
                cam=new GameObject("Motion lens").AddComponent<Camera>();
                cam.enabled=false;
                cam.transform.SetParent(root.transform,false);
                cam.orthographic=true;
                cam.nearClipPlane=.05f;
                cam.farClipPlane=3;
                cam.clearFlags=CameraClearFlags.SolidColor;
                cam.backgroundColor=new Color32(12,27,35,255);
                cam.aspect=960f/608;
            }
            catch {Dispose();throw;}
        }

        // The exporter welded coincident vertices and proved each of the 20 angular
        // seats contains exactly one connected cylinder. Reject any altered assignment.
        void ReadRollers(Transform t,Vector3 center,bool reference)
        {
            var m=t.GetComponent<MeshFilter>().sharedMesh;
            var vs=m.vertices;var ns=m.normals;var tri=m.triangles;
            var matrix=t.localToWorldMatrix;
            var normal=matrix.inverse.transpose;
            var ids=new int[vs.Length];
            var indices=new int[vs.Length];
            var pos=new List<Vector3>[20];var normals=new List<Vector3>[20];var faces=new List<int>[20];
            for(int i=0;i<vs.Length;i++)
            {
                var v=matrix.MultiplyPoint3x4(vs[i])-center;
                int sector=(Mathf.RoundToInt(Mathf.Atan2(v.y,v.z)*Mathf.Rad2Deg/36)+10)%10;
                int id=sector+(v.x<0?10:0);
                if ((id==0)!=reference) throw new InvalidOperationException("Reference seat");
                if(pos[id]==null)
                {
                    pos[id]=new List<Vector3>(); normals[id]=new List<Vector3>(); faces[id]=new List<int>();
                    seats[id]=Turn(-36*sector)*new Vector3(v.x>0?.045f:-.045f,0,.128f);
                }
                ids[i]=id;indices[i]=pos[id].Count;
                var p=v-seats[id];
                if(Mathf.Abs(p.x)>.03751f || new Vector2(p.y,p.z).magnitude>.02001f)
                    throw new InvalidOperationException("Roller dimensions");
                pos[id].Add(p);normals[id].Add(normal.MultiplyVector(ns[i]).normalized);
            }
            for(int k=0;k<tri.Length;k+=3)
            {
                int id=ids[tri[k]];
                if(id!=ids[tri[k+1]] || id!=ids[tri[k+2]]) throw new InvalidOperationException("Mixed roller triangle");
                for(int j=0;j<3;j++) faces[id].Add(indices[tri[k+(matrix.determinant<0?2-j:j)]]);
            }
            for(int i=0;i<20;i++) if(pos[i]!=null)
            {
                if(pos[i].Count!=288 || faces[i].Count!=564) throw new InvalidOperationException("Roller topology");
                var mesh=Own(new Mesh{name="Motion roller "+i});
                mesh.SetVertices(pos[i]);mesh.SetNormals(normals[i]);mesh.SetTriangles(faces[i],0);
                rollers[i]=Attach(mesh,i==0?3:2,mesh.name).transform;
            }
        }

        // Revolve a chamfered profile, including the ends of cage bridges.
        Mesh Ring(float h,float a,float b,float arc=360)
        {
            float c=Mathf.Min(.002f,h*.4f);
            var shape=new[]{new Vector2(-h,a+c),new Vector2(-h+c,a),new Vector2(h-c,a),
                new Vector2(h,a+c),new Vector2(h,b-c),new Vector2(h-c,b),new Vector2(-h+c,b),new Vector2(-h,b-c)};
            var vs=new List<Vector3>();var tr=new List<int>();
            int steps=arc<360?2:128;
            for(int i=0;i<=steps;i++)
            {
                foreach(var p in shape) vs.Add(Turn(i*arc/steps)*new Vector3(p.x,0,p.y));
                if(i==0)continue;
                for(int j=0;j<8;j++)
                {
                    int x=8*(i-1)+j,y=8*(i-1)+(j+1)%8;
                    tr.AddRange(new[]{x,x+8,y,y,x+8,y+8});
                }
            }
            if(arc<360) for(int i=1;i<7;i++) tr.AddRange(new[]{0,i,i+1,16,17+i,16+i});
            var mesh=Own(new Mesh{name="Teaching profile"});
            tr.Reverse();
            mesh.SetVertices(vs);mesh.SetTriangles(tr,0);mesh.RecalculateNormals();
            return mesh;
        }

        static Quaternion Turn(float degrees)=>Quaternion.AngleAxis(degrees,Vector3.right);
        internal void Pose(double time,int sample)
        {
            float theta=(float)(360*time);
            var orbit=Turn(theta);
            carrier.localRotation=orbit;
            inner.localRotation=Turn(theta*2);
            var spin=Turn(-theta*6);
            for(int j=0;j<20;j++)
            {
                var tilt=j==0 && sample==3?Quaternion.AngleAxis(14,Vector3.forward):Quaternion.identity;
                rollers[j].localPosition=orbit*seats[j];
                rollers[j].localRotation=orbit*tilt*spin;
            }
        }

        internal void CheckCircuit()
        {
            for(int k=0;k<=360;k++)
            {
                Pose(k/360.0,3);
                for(int i=0;i<20;i++)
                {
                    Vector3 seat=rollers[i].localPosition;
                    if(Mathf.Abs(new Vector2(seat.y,seat.z).magnitude-.128f)>.00001f ||
                       Mathf.Abs(seat.x-seats[i].x)>.00001f ||
                       Mathf.Abs(Vector3.Angle(rollers[i].right,Vector3.right)-(i==0?14:0))>.01f ||
                       Vector3.Distance(seat,carrier.localRotation*seats[i])>.00001f)
                        throw new InvalidOperationException("Motion path "+k+" / "+i);
                }
            }
        }

        internal void Render(MotionLesson lesson)
        {
            int cut=lesson.Cross?1:0;
            for(int i=0;i<2;i++) shell[i].enabled=race[i].enabled=i==cut;
            var direction=lesson.Cross?new Vector3(1,.13f,.32f):new Vector3(.49f,.22f,1);
            var basis=Quaternion.LookRotation(-direction,Vector3.up);
            var orbit=Quaternion.AngleAxis(lesson.Orbit.x,Vector3.up)*Quaternion.AngleAxis(lesson.Orbit.y,basis*Vector3.right);
            cam.transform.localPosition=orbit*direction;
            cam.transform.localRotation=orbit*basis;
            cam.orthographicSize=.211f/lesson.Zoom;
            for(int i=0;i<2;i++)
            {
                int sample=i==0?0:lesson.Sample;
                Pose(lesson.Time,sample);
                for(int j=0;j<4;j++) finishes[j].SetFloat("_Worn",
                    (sample==1 && j==0 || sample==2 && j==1 || sample==3 && j==3)?1:0);
                cam.targetTexture=scene;
                cam.Render();
                Vector3 c=cam.WorldToViewportPoint(Position);
                overlay.SetVector("_Center",c);
                overlay.SetVector("_Normal",cam.WorldToViewportPoint(Position+Vector3.right*.071f)-c);
                overlay.SetVector("_Actual",cam.WorldToViewportPoint(Position+Axis*.055f)-c);
                overlay.SetFloat("_Axes",lesson.Axes?1:0);
                overlay.SetFloat("_Spin",(float)(lesson.Time*-12*Math.PI));
                overlay.SetFloat("_Damage",sample==3?1:0);
                var previous=RenderTexture.active;
                bool srgb=GL.sRGBWrite;
                try
                {
                    GL.sRGBWrite=Views[i].sRGB;
                    Graphics.Blit(scene,Views[i],overlay);
                }
                finally { GL.sRGBWrite=srgb;RenderTexture.active=previous; }
            }
        }

        public void Dispose()
        {
            if(cam)cam.targetTexture=null;
            root.SetActive(false);
            Object.Destroy(root);
            foreach(var o in owned)
            {
                if(o is RenderTexture rt) rt.Release();
                Object.Destroy(o);
            }
            owned.Clear();
        }
    }
}
