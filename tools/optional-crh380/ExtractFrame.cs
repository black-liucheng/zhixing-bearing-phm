using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Batch mode, in a disposable copy of the CRH380 axle project with the supplied FBX.
public static class ExtractFrame
{
    const string Output="Assets/_Project/Resources/";
    static readonly Vector3 Midpoint=new Vector3(-.75589f,-.51118f,-1.25f);
    static readonly int[] Body={
        779,4,742,780,329,330,1333,1334,335,985,845,5,6,1329,1330,
        331,332,333,334,471,472,891,892,877,878,1289,1290,1067,1068,492,493,1325,1326,
        135,562,478,740,981,982,983,984,563,970,875,876
    };
    static int Finish(int id)
    {
        switch(id)
        {
            case 779: return 1;
            case 4: case 478: case 740: return 2;
            case 1333: case 1334: case 877: case 878: return 3;
            case 981: case 982: case 983: case 984: case 135: case 562: return 4;
            case 471: case 472: case 891: case 892: return 5;
            case 331: case 332: case 333: case 334: return 6;
            default: return Body.Contains(id)?7:8;
        }
    }

    static void Wheels()
    {
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/InspectionWorkshop.unity");
        var r=GameObject.Find("InspectionBogie").GetComponentsInChildren<MeshRenderer>(true)
            .Single(x=>x.name=="FrameAndWheelsets");
        Mesh src=r.GetComponent<MeshFilter>().sharedMesh;
        if(src.vertexCount!=13368 || src.subMeshCount!=4 || src.GetIndexCount(3)!=180 ||
           r.sharedMaterials[3].name!="M_Frame") throw new Exception("Check frame submesh");
        var dst=new Mesh{name="CRH380_Wheelsets",vertices=src.vertices,normals=src.normals,
            uv=src.uv,colors32=src.colors32,tangents=src.tangents,subMeshCount=3};
        for(int i=0;i<3;i++) dst.SetTriangles(src.GetTriangles(i),i,false);
        dst.bounds=src.bounds;
        if(dst.triangles.Length!=25944) throw new Exception("Unexpected wheelset");
        AssetDatabase.CreateAsset(dst,Output+dst.name+".asset");
        Debug.Log("[Extract] preserved 8648 wheelset triangles");
    }

    public static void Run()
    {
        const string path="Assets/Reference.fbx";
        using(var sha=System.Security.Cryptography.SHA256.Create())
        {
            if(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant()
            !="e7057a981b24ddd5cc5e92710618239ee6a0525d7dff8681becb1d7f5ffd49d6")
                throw new Exception("Different source geometry");
        }
        Wheels();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        var source=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        var parts=source.GetComponentsInChildren<MeshRenderer>(true);
        if(parts.Length!=1348 || (parts[779].bounds.size-new Vector3(2.9963f,.60047f,3.17f)).magnitude>.001f)
            throw new Exception("Unexpected FBX layout");
        var ids=Body.Concat(Enumerable.Range(370,8)).Concat(Enumerable.Range(973,4))
            .Concat(Enumerable.Range(1307,8)).Concat(Enumerable.Range(914,10))
            .Concat(Enumerable.Range(847,12))
            .Concat(new[]{686,687,688,689,690,691,693,694,1163,1164,1285,1286,1287,1288}).ToArray();
        var vertices=new List<Vector3>(); var normals=new List<Vector3>();
        var uv=new List<Vector2>(); var indices=new List<int>();
        foreach(int id in ids)
        {
            var r=parts[id];
            Mesh m=r.GetComponent<MeshFilter>().sharedMesh;
            var local=r.transform.localToWorldMatrix;
            var normal=local.inverse.transpose;
            int start=vertices.Count;
            var vs=m.vertices; var ns=m.normals; int material=Finish(id);
            for(int i=0;i<vs.Length;i++)
            {
                var p=local.MultiplyPoint3x4(vs[i])-Midpoint;
                // Register the four spring seats to the axle variant. Preserve spacing around
                // each axle and its guide pin, shorten the span between the two pairs.
                float x=Mathf.Abs(p.x), z=Mathf.Abs(p.z);
                float dx=x<=1.11f?.99121f:.56f, dz=z>=.68f?1.061f:(1.10f-.57f*1.061f)/.68f;
                float yScale=p.y>=0?1.079f:.89f;
                var v=new Vector3(Mathf.Sign(p.x)*(x<=1.11f?x*dx:1.11f*.99121f+(x-1.11f)*dx),
                    .5f+p.y*yScale,Mathf.Sign(p.z)*(z>=.68f?1.10f+(z-1.25f)*dz:z*dz));
                vertices.Add(v);
                normals.Add(Vector3.Scale(normal.MultiplyVector(ns[i]),new Vector3(1/dx,1/yScale,1/dz)).normalized);
                uv.Add(new Vector2(material,1));
            }
            var tri=m.triangles;
            for(int j=0;j<tri.Length;j+=3)
            {
                indices.Add(start+tri[j]);
                indices.Add(start+tri[j+(local.determinant<0?2:1)]);
                indices.Add(start+tri[j+(local.determinant<0?1:2)]);
            }
        }
        var mesh=new Mesh{name="CRH380_Frame",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
        mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0,uv); mesh.SetTriangles(indices,0);
        UnityEngine.Object.DestroyImmediate(source);
        new GameObject("Bake only").AddComponent<MeshCollider>().sharedMesh=mesh;
        Physics.SyncTransforms();
        var samples=Enumerable.Range(0,36).Select(i=>{
            float h=2*(i+.5f)/36-1, r=Mathf.Sqrt(1-h*h);
            return new Vector3(r*Mathf.Cos(i*2.399963f),h,r*Mathf.Sin(i*2.399963f));
        }).ToArray();
        for(int i=0;i<vertices.Count;i++)
        {
            float sum=0,blocked=0;
            foreach(var ray in samples)
            {
                float c=Vector3.Dot(normals[i],ray);
                if(c<.08f) continue;
                sum+=c;
                if(Physics.Raycast(vertices[i]+normals[i]*.0006f,ray,out var hit,.27f))
                    blocked+=c*(1-hit.distance/.27f);
            }
            uv[i]=new Vector2(uv[i].x,Mathf.Clamp(1-.87f*blocked/Mathf.Max(.01f,sum),.24f,1));
        }
        mesh.SetUVs(0,uv);
        Debug.Log("[Extract] "+ids.Length+" pieces, "+mesh.vertexCount+" vertices, "+indices.Count/3+" triangles "+mesh.bounds);
        AssetDatabase.CreateAsset(mesh,Output+mesh.name+".asset");
        AssetDatabase.SaveAssets();
        Debug.Log("[Extract] PASS");
    }
}
