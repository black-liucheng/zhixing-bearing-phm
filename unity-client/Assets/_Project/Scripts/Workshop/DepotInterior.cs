using System.Collections.Generic;
using UnityEngine;

namespace Zhixing.Workshop
{
    // One mesh for the static hall. Collisions are separate from the fine trim.
    internal sealed class DepotInterior : MonoBehaviour
    {
        const int Ivory=0xdee5e3, Steel=0x47616a, Ink=0x203944, Aqua=0x166468,
            Gold=0xffb527, Glass=0xcce5f2, Lamp=0xf7fcff;
        readonly List<Vector3> vertices=new List<Vector3>();
        readonly List<int> indices=new List<int>();
        readonly List<Color32> colors=new List<Color32>();
        readonly Dictionary<int, Material> paints=new Dictionary<int, Material>();
        Mesh mesh;
        Material finish;
        Font type;

        static Color32 Tone(int v) => new Color32((byte)(v>>16),(byte)(v>>8),(byte)v,
            (byte)(v==Glass || v==Lamp ? 0 : 255));

        public void Build(Transform model)
        {
            finish=new Material(Resources.Load<Shader>("DepotFinish"));
            type=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei","Arial"},64);
            Box(0,-.1f,0,12,.2f,14,0x8a9c9e,true);
            Box(0,4.58f,0,12,.2f,14,Ivory,true);
            for(int i=-3;i<=3;i++)
            {
                float z=i*2.15f;
                Box(0,4.22f,z,11.9f,.36f,.09f,Steel);
                Box(0,4.04f,z,11.9f,.05f,.24f,Ink);
                foreach(int k in new[]{-3,-1,1,3})
                {
                    Box(k*1.38f,3.98f,z,1.9f,.08f,.24f,Steel);
                    Box(k*1.38f,3.93f,z,1.82f,.04f,.19f,Lamp);
                }
            }
            foreach(int side in new[]{-1,1})
            {
                Side(side);
                End(side);
                // Guarded, flush grated channel along the original track bed.
                Box(1.79f*side,.007f,0,.49f,.012f,4.9f,0x0c2026);
                for(int i=-40;i<=40;i++)
                    Box(1.79f*side,.015f,i*.06f,.45f,.013f,.017f,Steel);
                Box(2.1f*side,.006f,0,.12f,.01f,5.3f,Gold);
                for(int i=-13;i<=13;i++)
                    Box(2.1f*side,.013f,.193f*i,.146f,.005f,.057f,Ink,false,35);
                Box(3.95f*side,.004f,0,.055f,.007f,12,0xe7eeea);
                Box(0,.004f,side*2.62f,4.25f,.007f,.055f,Gold);
                Box(0,.005f,side*4.4f,7.9f,.008f,.055f,Ivory);
            }
            mesh=new Mesh {name="Depot / fixed architecture",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
            mesh.SetVertices(vertices); mesh.SetColors(colors); mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var hall=gameObject.AddComponent<MeshRenderer>();
            hall.sharedMaterial=finish;
            hall.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach(var key in FindObjectsOfType<Light>())
                if(key.type==LightType.Directional && key.name=="Main Light")
                {
                    key.shadows=LightShadows.Soft;
                    key.shadowStrength=.65f;
                    key.shadowNormalBias=.18f;
                    key.shadowBias=.025f;
                }
            vertices.Clear(); indices.Clear(); colors.Clear();
            // Only override exterior finishes in the live scene. No FBX or shared asset writes.
            foreach(var r in model.GetComponentsInChildren<MeshRenderer>())
            {
                if(r.transform.parent.name=="Bearing" || r.name.StartsWith("Roller")) continue;
                bool shell=r.name=="Housing";
                Color c=r.sharedMaterial!=null && r.sharedMaterial.HasProperty("_Color") ?
                    r.sharedMaterial.color : Color.gray;
                int tone=shell?0x7c9199:r.name=="Fittings"?0x607884:
                    c.g>c.r+.04f ? 0x49696b : c.maxColorComponent>.68f?0x85969c:0x4c606a;
                if(!paints.TryGetValue(tone,out var paint))
                {
                    paint=new Material(finish){color=Tone(tone)};
                    paint.SetFloat("_Steel",shell ? .54f : .77f);
                    paints.Add(tone,paint);
                }
                var slots=r.sharedMaterials;
                for(int k=0;k<slots.Length;k++) slots[k]=paint;
                r.sharedMaterials=slots;
            }
        }

        void Side(int s)
        {
            Box(6*s,2.25f,0,.16f,4.5f,14,Ivory,true);
            Box(5.9f*s,.64f,0,.05f,1.28f,14,Aqua);
            Box(5.88f*s,1.35f,0,.04f,.06f,14,Gold);
            Box(5.86f*s,.12f,0,.09f,.24f,14,Ink);
            for(int i=-3;i<=3;i++)
            {
                float z=i*2.15f;
                Box(s*5.71f,2.25f,z,.24f,4.5f,.19f,Steel);
                Box(s*5.6f,.61f,z,.24f,1.22f,.26f,Gold);
                for(int j=0;j<3;j++) Box(s*5.47f,.4f+j*.31f,z,.04f,.119f,.26f,Ink);
                if(i==3) continue;
                Box(5.84f*s,2.97f,z+1.075f,.09f,1.75f,2,Steel);
                for(int j=0;j<3;j++)
                    for(int k=0;k<2;k++)
                        Box(5.78f*s,2.57f+k*.82f,z+.45f+j*.625f,.045f,.78f,.582f,Glass);
                if(i==-2 || i==1) Cabinet(s,z+1.08f);
            }
            // Braced wall panels and utility runs.
            for(int i=-16;i<=16;i++)
                Box(s*5.899f,1.65f,i*.41f,.048f,.64f,.012f,0x97aaab);
            for(int i=-3;i<=3;i++)
                Box(s*5.37f,3.58f,i*2.15f,.72f,.045f,.055f,Ink);
            Box(s*5.24f,3.62f,0,.1f,.095f,13.75f,Gold);
            Box(s*5.25f,3.81f,0,.14f,.12f,13.75f,Steel);
            Box(s*5.47f,1.84f,0,.1f,.83f,2.25f,Ink);
            Box(s*5.405f,1.84f,-.94f*s,.028f,.72f,.19f,Gold);
            Sign(s*5.40f,1.84f,0,90*s,"检修工位   02",.25f);
        }

        void Cabinet(int s,float z)
        {
            Box(s*5.34f,.52f,z,.75f,1,1.76f,Ink,true);
            Box(s*5.32f,1.06f,z,.83f,.07f,1.83f,0xb6c1bf);
            for(int j=-1;j<=1;j+=2)
                for(int k=0;k<4;k++)
                {
                    Box(s*4.948f,.228f+.217f*k,z+j*.42f,.045f,.195f,.813f,Aqua);
                    Box(s*4.899f,.28f+.217f*k,z+j*.42f,.06f,.032f,.45f,Ivory);
                }
            Box(s*5.35f,1.22f,z+.36f,.4f,.26f,.65f,Gold);
            Box(s*5.35f,1.27f,z+.36f,.41f,.042f,.66f,Ink);
            Box(s*5.35f,1.37f,z+.36f,.07f,.06f,.26f,Ink);
        }

        void End(int s)
        {
            Box(0,2.25f,7*s,12,4.5f,.16f,Ivory,true);
            Box(0,.62f,6.9f*s,12,1.24f,.09f,Aqua);
            Box(0,1.32f,6.87f*s,12,.06f,.055f,Gold);
            Box(0,1.88f,6.74f*s,5.25f,3.76f,.25f,Ink);
            for(int k=0;k<17;k++)
                Box(0,.11f+.204f*k,6.59f*s,4.79f,.193f,.11f,0x8c9fa2);
            for(int k=-2;k<=2;k++)
                Box(k*.86f,2.25f,6.49f*s,.77f,.4f,.06f,0x395660);
            Box(0,3.84f,6.49f*s,5.4f,.6f,.25f,Aqua);
            Sign(0,3.84f,6.33f*s,s==1?0:180,"02   /   车辆检修库     DEPOT",.29f);
            foreach(int k in new[]{-1,1})
            {
                Box(k*2.8f,.47f,6.14f*s,.15f,.94f,.15f,Gold,true);
                Box(k*2.8f,.73f,6.14f*s,.16f,.12f,.16f,Ink);
                Box(k*4.14f,1.2f,6.81f*s,1.12f,2.4f,.15f,Steel);
                Box(k*4.14f,1.72f,6.71f*s,.79f,.68f,.05f,Glass);
                Box(k*4.14f,2.59f,6.77f*s,.62f,.2f,.1f,Aqua);
            }
        }

        void Sign(float x,float y,float z,float yaw,string text,float size)
        {
            var obj=new GameObject("Bay identification");
            obj.transform.SetParent(transform,false);
            obj.transform.localPosition=new Vector3(x,y,z);
            obj.transform.localRotation=Quaternion.Euler(0,yaw,0);
            var sign=obj.AddComponent<TextMesh>();
            sign.font=type; sign.fontSize=64; sign.characterSize=size/6.4f;
            sign.anchor=TextAnchor.MiddleCenter; sign.text=text;
            obj.GetComponent<MeshRenderer>().sharedMaterial=type.material;
        }

        void Box(float x,float y,float z,float w,float h,float d,int tint,bool solid=false,float yaw=0)
        {
            var p=new Vector3(x,y,z);
            var rot=Quaternion.Euler(0,yaw,0);
            var a=rot*Vector3.right*w*.5f;
            var b=Vector3.up*h*.5f;
            var c=rot*Vector3.forward*d*.5f;
            var color=Tone(tint);
            Face(p+c,a,b,color); Face(p-c,b,a,color);
            Face(p+a,b,c,color); Face(p-a,c,b,color);
            Face(p+b,c,a,color); Face(p-b,a,c,color);
            if(solid)
            {
                var box=gameObject.AddComponent<BoxCollider>();
                box.center=p; box.size=new Vector3(w,h,d);
            }
        }

        void Face(Vector3 p,Vector3 u,Vector3 v,Color32 color)
        {
            int n=vertices.Count;
            vertices.Add(p-u-v); vertices.Add(p+u-v); vertices.Add(p+u+v); vertices.Add(p-u+v);
            for(int k=0;k<4;k++)colors.Add(color);
            indices.Add(n);indices.Add(n+1);indices.Add(n+2);
            indices.Add(n);indices.Add(n+2);indices.Add(n+3);
        }

        void OnDestroy()
        {
            Destroy(mesh); Destroy(type); Destroy(finish);
            foreach(var item in paints.Values) Destroy(item);
        }
    }
}
