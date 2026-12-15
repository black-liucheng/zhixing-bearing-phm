using System.Collections.Generic;
using UnityEngine;

namespace Zhixing.Workshop
{
    // Visual fittings only. These are not colliders or additional inspection targets.
    internal sealed class CaseTrim
    {
        readonly List<Vector3> positions = new List<Vector3>();
        readonly List<Vector2> spec = new List<Vector2>();
        readonly List<int> triangles = new List<int>();

        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int finish)
        {
            int at = positions.Count;
            positions.Add(a); positions.Add(b); positions.Add(c); positions.Add(d);
            for (int i = 0; i < 4; i++) spec.Add(new Vector2(finish, 1));
            triangles.Add(at); triangles.Add(at+1); triangles.Add(at+2);
            triangles.Add(at); triangles.Add(at+2); triangles.Add(at+3);
        }

        void Plate(Vector3 center, Vector3 axis, float width, float height, float thickness, int finish)
        {
            Vector3 front = Vector3.Cross(Vector3.up, axis);
            Vector3 x = axis * (width * .5f), y = Vector3.up * (height * .5f), z = front * (thickness * .5f);
            Vector3 p = center + z, q = center - z;
            Face(p-x-y,p-x+y,p+x+y,p+x-y,finish);
            Face(q-x-y,q+x-y,q+x+y,q-x+y,finish);
            Face(p-x-y,p+x-y,q+x-y,q-x-y,finish);
            Face(p-x+y,q-x+y,q+x+y,p+x+y,finish);
            Face(p-x-y,q-x-y,q-x+y,p-x+y,finish);
            Face(p+x-y,p+x+y,q+x+y,q+x-y,finish);
        }

        void Disc(Vector3 center, Vector3 normal, float radius, float depth, int sides, int finish)
        {
            Vector3 a = Vector3.up * radius, b = Vector3.Cross(normal, a);
            var end = center + normal * depth;
            for (int i = 0; i < sides; i++)
            {
                float u = i * Mathf.PI * 2 / sides, v = (i+1) * Mathf.PI * 2 / sides;
                var p = Mathf.Cos(u)*a + Mathf.Sin(u)*b;
                var q = Mathf.Cos(v)*a + Mathf.Sin(v)*b;
                Face(center+p,center+q,end+q,end+p,finish);
                Face(end,end+p,end+q,end,finish);
            }
        }

        Mesh Complete(string name)
        {
            var mesh = new Mesh {name=name};
            mesh.SetVertices(positions);
            mesh.SetUVs(0,spec);
            mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }

        internal Mesh Cover()
        {
            // A neutral inspection plate avoids mirroring supplier lettering at opposite corners.
            Vector3 axis = new Vector3(.286f,0,1).normalized;
            Vector3 n = Vector3.Cross(Vector3.up,axis);
            Vector3 plate = new Vector3(.0795f,.008f,-.304f);
            Plate(plate,axis,.149f,.091f,.007f,7);
            Plate(plate+n*.004f,axis,.143f,.084f,.002f,8);
            for(int i=0;i<4;i++)
            {
                var point = plate + n*.005f + axis*((i%2==0 ? -1:1)*.063f)
                    + Vector3.up*((i<2 ? -1:1)*.033f);
                Disc(point,n,.0043f,.002f,12,6);
            }
            for (int i=0;i<5;i++)
                Plate(plate+n*.0054f+Vector3.up*(.023f-.011f*i),axis,
                    i==0?.102f:i==4?.066f:.094f, i==0?.006f:.0025f,.0008f,i==0?9:7);
            // Turned central cover, sealing lip and recessed plugs.
            var end = new Vector3(.2238f,0,0);
            Disc(end,Vector3.right,.110f,.0045f,80,7);
            Disc(end+Vector3.right*.0045f,Vector3.right,.106f,.0035f,80,6);
            Disc(end+Vector3.right*.008f,Vector3.right,.100f,.001f,80,10);
            Disc(end+Vector3.right*.009f,Vector3.right,.035f,.004f,56,7);
            Disc(end+Vector3.right*.013f,Vector3.right,.031f,.008f,48,6);
            Disc(end+Vector3.right*.021f,Vector3.right,.014f,.001f,6,7);
            for(int i=0;i<3;i++)
            {
                float t=i*2*Mathf.PI/3;
                var p=end+new Vector3(.009f,.076f*Mathf.Cos(t),.076f*Mathf.Sin(t));
                Disc(p,Vector3.right,.011f,.003f,20,7);
                Disc(p+Vector3.right*.003f,Vector3.right,.009f,.005f,6,6);
                Disc(p+Vector3.right*.008f,Vector3.right,.004f,.0006f,6,7);
            }
            return Complete("Cover and neutral plate");
        }

        internal Mesh Bracket()
        {
            foreach (int sign in new[]{-1,1})
            {
                Plate(new Vector3(.112f*sign,.293f,-.503f),Vector3.forward,.133f,.524f,.026f,11);
                Plate(new Vector3(.128f*sign,.312f,-.503f),Vector3.forward,.074f,.372f,.012f,5);
                Disc(new Vector3(.108f*sign,.047f,-.503f),Vector3.right*sign,.069f,.021f,32,11);
                Disc(new Vector3(.129f*sign,.047f,-.503f),Vector3.right*sign,.038f,.012f,32,7);
                Disc(new Vector3(.141f*sign,.047f,-.503f),Vector3.right*sign,.024f,.014f,6,6);
            }
            Plate(new Vector3(0,.507f,-.503f),Vector3.forward,.195f,.049f,.296f,11);
            return Complete("Frame ties");
        }
    }
}
