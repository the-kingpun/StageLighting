using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace StageLighting
{
    /// <summary>
    /// Reads the triangulated OBJ files written by tools/build_parcan.py. OBJ is right-handed and
    /// Unity is left-handed, so X is mirrored and the winding reversed.
    /// </summary>
    internal class ObjModel
    {
        public class Part
        {
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Color> Colors = new List<Color>();
            public readonly List<int> Triangles = new List<int>();
        }

        public readonly Dictionary<string, Part> Parts = new Dictionary<string, Part>();

        public static ObjModel Parse(TextReader reader)
        {
            var model = new ObjModel();
            Part part = null;
            int firstVertex = 1, vertexCount = 0;
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                string[] f = line.Split(' ');
                switch (f[0])
                {
                    case "o":
                        firstVertex += vertexCount;
                        vertexCount = 0;
                        model.Parts[f[1]] = part = new Part();
                        break;
                    case "v":
                        vertexCount++;
                        part.Vertices.Add(new Vector3(-Num(f[1]), Num(f[2]), Num(f[3])));
                        if (f.Length >= 7)
                        {
                            part.Colors.Add(new Color(Num(f[4]), Num(f[5]), Num(f[6]), 1f));
                        }
                        break;
                    case "vn":
                        part.Normals.Add(new Vector3(-Num(f[1]), Num(f[2]), Num(f[3])));
                        break;
                    case "f":
                        // Each corner is "n//n": positions and normals share an index.
                        for (int i = 3; i >= 1; i--)
                        {
                            part.Triangles.Add(int.Parse(f[i].Substring(0, f[i].IndexOf('/')), CultureInfo.InvariantCulture) - firstVertex);
                        }
                        break;
                }
            }
            return model;
        }

        public Mesh ToMesh(string partName)
        {
            Part part = Parts[partName];
            var mesh = new Mesh { name = "StageLighting_" + partName };
            mesh.SetVertices(part.Vertices);
            mesh.SetNormals(part.Normals);
            if (part.Colors.Count > 0)
            {
                mesh.SetColors(part.Colors);
            }
            mesh.SetTriangles(part.Triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static float Num(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    }
}
