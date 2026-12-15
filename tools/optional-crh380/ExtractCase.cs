using UnityEditor;
using UnityEngine;
using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;

// Run in the isolated study project with the supplied FBX, never in the G project.
public static class ExtractCase
{
    static Vector3 Origin = new Vector3(.2328f,-.51118f,0);
    static bool Body(int id) => id==336 || id==912;
    static readonly int[] Ignore = {181,182,235,269,462,470,882,886,513,665,666,667,668,798,799,800,801,830,831,832,833};
    static int Finish(int id)
    {
        if (Body(id)) return 1;
        if (id==3) return 2;
        if (id==452 || id==487) return 3;
        if (id==874) return 4;
        if (id==483 || id==685 || id==721 || id==890 || id==1347) return 5;
        return 6;
    }

    public static void Run()
    {
        UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
        const string path = "Assets/Reference.fbx";
        using(var sha=System.Security.Cryptography.SHA256.Create())
        {
            string hash=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();
            if(hash!="e7057a981b24ddd5cc5e92710618239ee6a0525d7dff8681becb1d7f5ffd49d6")
                throw new Exception("Different source geometry");
        }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var model = UnityEngine.Object.Instantiate(prefab);
        var parts = model.GetComponentsInChildren<MeshRenderer>(true);
        if (parts.Length!=1348 || (parts[3].bounds.center-new Vector3(.39108f,-.51118f,0)).magnitude>.001f ||
            Mathf.Abs(parts[336].bounds.size.z-.84924f)>.001f)
            throw new Exception("FBX order changed. Inspect the geometry first.");
        var ids=Enumerable.Range(0,parts.Length).Where(i=>{
            var c=parts[i].bounds.center;
            return c.x>.10f && c.x<.41f && c.z>-.60f && c.z<.36f && c.y<.20f && !Ignore.Contains(i);
        }).ToArray();
        Debug.Log("[Extract] pieces="+ids.Length+" IDs="+string.Join(",",ids));
        var assembled = new List<Mesh>();
        foreach(bool body in new[]{true,false})
        {
            var vertices=new List<Vector3>(); var normals=new List<Vector3>();
            var uv=new List<Vector2>(); var indices=new List<int>();
            foreach(int id in ids.Where(x=>Body(x)==body))
            {
                var renderer=parts[id];
                Mesh m=renderer.GetComponent<MeshFilter>().sharedMesh;
                var local=renderer.transform.localToWorldMatrix;
                var normal=local.inverse.transpose;
                int start=vertices.Count;
                foreach(var point in m.vertices)
                {
                    Vector3 v=local.MultiplyPoint3x4(point)-Origin;
                    // Align to the original frame seat and leave the wheelset and arm clearance intact.
                    v.x*=1.14f; v.y*=1.079f; v.z*=1.061f;
                    vertices.Add(v); uv.Add(new Vector2(Finish(id),1));
                }
                foreach(var n in m.normals)
                    normals.Add(Vector3.Scale(normal.MultiplyVector(n),new Vector3(1/1.14f,1/1.079f,1/1.061f)).normalized);
                int[] triangles=m.triangles;
                for(int j=0;j<triangles.Length;j+=3)
                {
                    indices.Add(start+triangles[j]);
                    indices.Add(start+triangles[j+(local.determinant<0?2:1)]);
                    indices.Add(start+triangles[j+(local.determinant<0?1:2)]);
                }
            }
            var mesh=new Mesh{name=body?"CRH380_Cast":"CRH380_Fittings"};
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0,uv); mesh.SetTriangles(indices,0);
            if(normals.Count!=vertices.Count) throw new Exception("Missing normals");
            assembled.Add(mesh);
            new GameObject("Occluder").AddComponent<MeshCollider>().sharedMesh=mesh;
        }
        Physics.SyncTransforms();
        var samples=Enumerable.Range(0,42).Select(i=>{
            float h=2*(i+.5f)/42-1, r=Mathf.Sqrt(1-h*h);
            return new Vector3(r*Mathf.Cos(i*2.399963f),h,r*Mathf.Sin(i*2.399963f));
        }).ToArray();
        foreach(var mesh in assembled)
        {
            var v=mesh.vertices; var n=mesh.normals; var uv=mesh.uv;
            for(int i=0;i<v.Length;i++)
            {
                float sum=0,blocked=0;
                foreach(var ray in samples)
                {
                    float cosine=Vector3.Dot(n[i],ray);
                    if(cosine<.08f) continue;
                    sum+=cosine;
                    if(Physics.Raycast(v[i]+n[i]*.0005f,ray,out var hit,.14f))
                        blocked+=cosine*(1-hit.distance/.14f);
                }
                uv[i].y=Mathf.Clamp(1-.85f*blocked/Mathf.Max(.01f,sum),.22f,1);
            }
            mesh.uv=uv;
            Debug.Log("[Extract] "+mesh.name+" verts="+mesh.vertexCount+" triangles="+mesh.triangles.Length/3+" bounds="+mesh.bounds);
            AssetDatabase.CreateAsset(mesh,"Assets/_Project/Resources/"+mesh.name+".asset");
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[Extract] PASS");
    }
}
