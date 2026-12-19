using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Fit in metres in the source T-pose, then convert once into bone space.
// No run-time mesh generation, per-person texture copies or edits to imported FBXs.
static class PaintedKitBuilder
{
    const string Folder = "Assets/Resources/PaintedKit/";
    const int Ink=0, Gold=1, Cream=2, Wine=3, Wool=4, Lens=5, Stitch=6, Hair=-1;
    static readonly string[] Pigments = { "211c28","ce8b39","f3d6a3","a13737","365153","282136","88402c" };

    [MenuItem("BarCrawl/Art/Bake painted wardrobe")]
    static void Bake()
    {
        if (EditorApplication.isPlaying) return;
        foreach (string id in new[]{"Frat21","Denim","Bomber"})
        {
            string path = id == "Frat21" ? "Assets/Characters/Frat21/Frat21.prefab" : $"Assets/Resources/NPC/{id}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!prefab) { Debug.LogWarning("Missing " + path); continue; }
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
            try { Build(id,go.GetComponentInChildren<Animator>()); }
            finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene); }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Wardrobe kits baked");
    }

    static Color Paint(string hex)
    {
        ColorUtility.TryParseHtmlString("#"+hex,out var result);
        return result;
    }

    static void Build(string id, Animator anim)
    {
        bool frat = id == "Frat21", denim = id == "Denim";
        var skin = anim.GetComponentInChildren<SkinnedMeshRenderer>();
        var mesh = new Mesh();
        skin.BakeMesh(mesh);
        var points = mesh.vertices;
        for (int i=0;i<points.Length;i++) points[i] = skin.transform.TransformPoint(points[i]);
        var uv = mesh.uv;
        var tris = mesh.triangles;
        Object.DestroyImmediate(mesh);
        float eyeY = frat ? 1.528f : denim ? 1.536f : 1.643f;
        float gap = frat ? .041f : denim ? .033f : .042f;
        float cx = frat ? .006f : 0;
        float front = frat ? .103f : denim ? .128f : .086f;
        float tilt = frat ? -.070f : 0;

        // Classify actual texels in bind space so articulation cannot move a dye boundary.
        Color32 Zone(Vector3 p)
        {
            float x = Mathf.Abs(p.x-cx), y = p.y, z=p.z;
            float dx = (x-gap)/(denim ? .014f : .016f);
            float dy = (y-eyeY-tilt*p.x)/.014f;
            if (z > front-.058f && dx*dx+dy*dy < 1f)
                return new Color32(0,0,0,255);
            bool hair = frat ? y>1.42f && (x>.09f && z>-.16f && y>1.51f || z<-.06f && y<1.51f && x<.112f)
                : denim ? y>1.415f && (x>.078f || y>1.603f || z<-.039f)
                : y>1.744f || (y>1.708f && z<.02f);
            if (hair) return new Color32(255,0,0,0);
            bool top = frat ? y>.87f && y<1.35f && x<.346f && !(y>1.198f && x<.067f && z>-.05f)
                : denim ? y>1.117f && y<1.414f && x<.30f && !(y>1.30f && x<.055f)
                : y>1.01f && y<1.46f && x<.695f && !(y>1.343f && x<.073f);
            if (top)
            {
                // Red and blue are free inside the green shirt region. Store two fabric
                // patterns here so every outfit shares the original texture and UV set.
                float seam = Mathf.Abs(y - (frat ? 1.045f : denim ? 1.23f : 1.18f));
                int stripe = seam < .029f ? 255 : seam > .041f && seam < .052f ? 215 : 0;
                float Warp(float value) => Mathf.Abs(Mathf.Repeat(value,.096f)-.048f);
                int Band(float d) => d < .016f ? 102 : d > .026f && d < .031f ? 64 : 0;
                int plaid = Band(Warp(x+.007f*Mathf.Sin(15*y)))+Band(Warp(y+.006f*Mathf.Sin(25*x)));
                return new Color32((byte)plaid,255,(byte)stripe,0);
            }
            float waist = frat ? .935f : denim ? 1.121f : 1.023f;
            if (y<waist && y>(frat ? .665f : .265f)) return new Color32(0,0,255,0);
            return default;
        }
        var regions = BakeMap(id,uv,tris,points,Zone);
        string asset = Folder+id+".asset";
        var kit = AssetDatabase.LoadAssetAtPath<PaintedKit>(asset);
        if (!kit)
        {
            kit=ScriptableObject.CreateInstance<PaintedKit>();
            AssetDatabase.CreateAsset(kit,asset);
        }
        else
        {
            foreach (var item in AssetDatabase.LoadAllAssetsAtPath(asset))
                if (item != kit) Object.DestroyImmediate(item,true);
        }
        T Add<T>(T item,string name) where T:Object
        {
            item.name=name;
            AssetDatabase.AddObjectToAsset(item,kit);
            return item;
        }
        var shader = Shader.Find("BarCrawl/PaintedCloth");
        kit.body=Add(new Material(shader),id+" Paint");
        kit.body.SetTexture("_BaseMap",skin.sharedMaterial.GetTexture("_BaseMap"));
        kit.body.SetTexture("_Regions",regions);
        var palette=Add(new Texture2D(Pigments.Length,1,TextureFormat.RGBA32,false),"Pigments");
        palette.filterMode=FilterMode.Point;
        palette.wrapMode=TextureWrapMode.Clamp;
        palette.SetPixels(Array.ConvertAll(Pigments,Paint));
        palette.Apply();
        kit.trim=Add(new Material(shader),id+" Trim");
        kit.trim.SetTexture("_BaseMap",palette);
        kit.trim.SetFloat("_Trim",1);
        kit.trim.EnableKeyword("_TRIM");
        kit.originalHair=Paint(frat ? "d59752" : denim ? "bb4725" : "382822");

        var head = new Sculpt(anim.GetBoneTransform(HumanBodyBones.Head));
        var chest = new Sculpt(anim.GetBoneTransform(HumanBodyBones.Chest));
        Mesh Part(string label,Sculpt model) => Add(model.Finish(),label);
        kit.frames = new Mesh[3];
        for (int i=1;i<=2;i++)
        {
            bool sun = i==2;
            int rim = sun ? Ink : Gold;
            float width = gap*.9f, h=width*(sun?.71f:.94f);
            Vector3 At(float x,float y,float z) => new(cx+x,eyeY+y+tilt*x,front+z);
            foreach (int side in new[]{-1,1})
            {
                Vector3 Edge(float t)
                {
                    float Corner(float v) => sun ? Mathf.Sign(v)*Mathf.Pow(Mathf.Abs(v),.57f) : v;
                    float x = Corner(Mathf.Cos(t)), y = Corner(Mathf.Sin(t));
                    return At(side*(gap+width*x*(1+.09f*y)),y*h,.007f-.009f*x);
                }
                for (int j=0;j<16;j++)
                {
                    var a=Edge(j*Mathf.PI/8);
                    var b=Edge((j+1)*Mathf.PI/8);
                    head.Rod(a,b,sun?.005f:.0023f,rim);
                    if (sun) head.Face(At(side*gap,0,.011f),a,b,Lens,Vector3.forward);
                }
                var pin=Edge(0);
                head.Rod(pin,At(side*(gap+width+.023f),.003f,-.096f),.0035f,rim);
                head.Bead(pin+Vector3.forward*.004f,new(.004f,.003f,.003f),Cream);
            }
            head.Rod(At(-.012f,.012f,.017f),At(.012f,.012f,.017f),.0038f,rim);
            kit.frames[i]=Part(sun?"Roadhouse shades":"Wire rounds",head);
        }

        float crown = frat ? 1.618f : denim ? 1.614f : 1.703f;
        float rz = frat ? .146f : denim ? .159f : .136f;
        float rx = frat ? .128f : denim ? .158f : .134f;
        float z0 = frat ? -.085f : denim ? .023f : -.03f;
        Vector3 crownBase = new(cx,crown,z0);
        Vector3 Up(float h) => crownBase+Vector3.up*h;
        void Band(float y,float h,float lo,float hi,int pigment)
            => head.Ring(Up(y),h,rx,rz,lo,hi,pigment,16);
        void Cap(int pigment)
        {
            Band(-.014f,.07f,.98f,1.05f,pigment);
            Band(.056f,.063f,1.05f,.87f,pigment);
            Band(.119f,.035f,.87f,.57f,pigment);
            Band(.154f,.017f,.57f,.001f,pigment);
        }
        Cap(Wine);
        Band(-.024f,.055f,1.12f,1.12f,Wine);
        for (int j=0;j<32;j++)
        {
            float t=j*Mathf.PI/16;
            Vector3 edge=new Vector3(rx*Mathf.Sin(t),0,rz*Mathf.Cos(t));
            head.Rod(Up(-.021f)+edge*1.114f,Up(.023f)+edge*1.114f,.003f,Stitch);
        }
        Band(-.024f,.006f,1.13f,1.13f,Stitch);
        Band(.02f,.01f,1.13f,1.13f,Cream);
        Band(.03f,.009f,1.13f,1.03f,Wine);
        head.Bead(Up(.002f)+new Vector3(-.049f,0,rz*1.05f),new(.025f,.023f,.009f),Gold);
        kit.hats=new Mesh[3];
        kit.hats[1]=Part("Dock beanie",head);
        Cap(Wool);
        Band(.018f,.024f,1.07f,1.07f,Ink);
        Band(.021f,.006f,1.08f,1.08f,Gold);
        Band(-.031f,.05f,1.51f,1.03f,Wool);
        Band(-.04f,.009f,1.51f,1.51f,Ink);
        Band(-.04f,.02f,1.51f,.96f,Ink);
        kit.hats[2]=Part("Bucket hat",head);

        // Tuck the original backwards bill and flyaway spikes under replacement crowns.
        // Sparse bind-pose deltas keep the source rig, weights, UVs and hands intact.
        if (frat)
        {
            var indices = new List<int>();
            var adjusted = new List<Vector3>();
            var original = skin.sharedMesh.vertices;
            for (int i=0;i<points.Length;i++)
            {
                var p=points[i];
                Vector3 dest=p;
                if (p.y>1.394f && p.y<1.542f && p.z<-.149f)
                {
                    dest.z=-.149f+(p.z+.149f)*.11f;
                    dest.y+=(-.149f-p.z)*.65f;
                }
                if (p.y>1.57f)
                {
                    float k=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.57f,1.61f,p.y));
                    var radial = new Vector2((p.x-cx)/.104f,(p.z-z0)/.125f);
                    radial = Vector2.ClampMagnitude(radial,1);
                    dest.x=Mathf.Lerp(p.x,cx+radial.x*.104f,k);
                    dest.z=Mathf.Lerp(p.z,z0+radial.y*.125f,k);
                }
                if ((dest-p).sqrMagnitude < .0000001f) continue;
                indices.Add(i);
                adjusted.Add(original[i]+skin.transform.InverseTransformVector(dest-p));
            }
            kit.tuckedIndices=indices.ToArray();
            kit.tuckedPositions=adjusted.ToArray();
        }
        // Locks follow a broken sweep, with a few flyaways and an uneven part.
        void Lock(Vector3 root, Vector3 bend, Vector3 tip, float radius)
        {
            head.Curl(root,bend,tip,radius);
        }
        void Fringe()
        {
            for(int j=0;j<17;j++)
            {
                float a=j*2*Mathf.PI/17;
                Vector3 d=new(Mathf.Sin(a)*rx,0,Mathf.Cos(a)*rz);
                float drop=.016f+.018f*Mathf.Sin(17*j);
                Lock(Up(.10f)+d*.71f,Up(.034f)+d*1.52f,Up(-drop)+d*.97f+Vector3.right*.027f,.033f);
            }
        }
        kit.hair=new Mesh[3];
        Cap(Hair);
        Fringe();
        for(int j=0;j<8;j++)
        {
            float q=(j-3.5f)/3.5f;
            float h=.142f-.055f*q*q+.018f*Mathf.Sin(j*1.7f);
            Vector3 root=Up(.012f)+new Vector3(q*rx*.75f,0,rz*.70f);
            Vector3 curl=root+new Vector3(.068f,h*1.4f,.085f);
            Lock(root,curl,root+new Vector3(-.042f-.024f*Mathf.Sin(j),h,-.033f),.042f);
        }
        kit.hair[1]=Part("Swept quiff",head);
        Cap(Hair);
        Fringe();
        head.Bead(Up(.156f)+Vector3.back*.032f,new(.068f,.024f,.074f),Wine);
        head.Bead(Up(.2f)+Vector3.back*.041f,new(.076f,.060f,.077f),Hair);
        for(int j=0;j<9;j++)
        {
            float t=j*2*Mathf.PI/9;
            var offset=new Vector3(Mathf.Sin(t),0,Mathf.Cos(t));
            Lock(Up(.149f)+Vector3.back*.04f,Up(.234f)+offset*.092f+Vector3.back*.04f,
                Up(.239f+.017f*Mathf.Cos(14*j))+offset*.051f+Vector3.back*.08f,.031f);
        }
        kit.hair[2]=Part("Top knot",head);

        kit.collars=new Mesh[3];
        float neck=frat?1.297f:denim?1.36f:1.407f;
        float bib=frat?.127f:denim?.112f:.137f;
        Vector3 Neck(float x,float y,float z) => new(x,neck+y,z);
        chest.Ring(Neck(0,-.05f,0),.047f,.141f,bib,1.10f,.94f,Stitch,12);
        chest.Ring(Neck(0,-.026f,0),.056f,.141f,bib,1.11f,.76f,Wine,12);
        chest.Ring(Neck(0,.025f,0),.007f,.141f,bib,.77f,.72f,Cream,12);
        var tip=Neck(.018f,-.147f,bib+.008f);
        for(int j=-3;j<3;j++)
        {
            Vector3 Fold(int k) => Neck(k*.042f,-.028f+.004f*k*k,bib+.015f-.007f*k*k+.006f*(k%2));
            chest.Face(Fold(j),Fold(j+1),tip,Wine,Vector3.forward);
            chest.Rod(Fold(j),Fold(j+1),.003f,Gold);
        }
        chest.Rod(tip,Neck(.125f,-.016f,bib-.054f),.004f,Cream);
        for(int j=-2;j<=2;j++)
        {
            var p=Neck(.031f*j,-.060f+.004f*j*j,bib+.02f-.004f*j*j);
            chest.Bead(p,new(.005f,.008f,.004f),Gold);
        }
        chest.Rod(tip,Neck(-.125f,-.016f,bib-.054f),.004f,Cream);
        kit.collars[1]=Part("Bandana",chest);
        foreach(int side in new[]{-1,1})
        {
            Vector3 Link(int k) => Neck(.0105f*side*k,-.204f+.012f*k+.0009f*k*k,bib+.016f-.0009f*k*k);
            for(int j=0;j<10;j++) chest.Rod(Link(j),Link(j+1),j%2==0?.005f:.007f,Gold);
            chest.Rod(Link(10),Neck(.078f*side,-.018f,-.047f),.006f,Gold);
        }
        chest.Bead(Neck(0,-.225f,bib+.016f),new(.028f,.034f,.008f),Gold);
        chest.Bead(Neck(0,-.225f,bib+.023f),new(.016f,.02f,.005f),Ink);
        kit.collars[2]=Part("Gold chain",chest);
        EditorUtility.SetDirty(kit);
    }

    sealed class Sculpt
    {
        readonly Transform bone;
        readonly List<Vector3> pos=new();
        readonly List<Vector2> uv=new();
        public Sculpt(Transform target) => bone=target;
        public void Face(Vector3 a,Vector3 b,Vector3 c,int pigment,Vector3 outward)
        {
            if (Vector3.Dot(Vector3.Cross(b-a,c-a),outward)<0) (c,b)=(b,c);
            float shade=.79f+.055f*((pos.Count/3*7)%8);
            var st=new Vector2((pigment+.5f)/Pigments.Length,shade);
            pos.Add(bone.InverseTransformPoint(a));
            pos.Add(bone.InverseTransformPoint(b));
            pos.Add(bone.InverseTransformPoint(c));
            uv.Add(st); uv.Add(st); uv.Add(st);
        }
        void Tube(Vector3 a,Vector3 b,Vector3 u,Vector3 v,float start,float end,int paint,int n)
        {
            Vector3 Radial(int i) => u*Mathf.Cos(i*2*Mathf.PI/n)+v*Mathf.Sin(i*2*Mathf.PI/n);
            for(int i=0;i<n;i++)
            {
                var r=Radial(i);
                var s=Radial(i+1);
                Face(a+r*start,b+r*end,b+s*end,paint,r+s);
                Face(a+r*start,b+s*end,a+s*start,paint,r+s);
            }
        }
        public void Curl(Vector3 root,Vector3 bend,Vector3 tip,float radius)
        {
            // Transport the cross section along a quadratic curve, tapering to the tip.
            Vector3 u=Vector3.right;
            var prev=new Vector3[7];
            var next=new Vector3[7];
            for(int i=0;i<=6;i++)
            {
                float t=i/6f;
                var a=Vector3.Lerp(root,bend,t);
                var b=Vector3.Lerp(bend,tip,t);
                var center=Vector3.Lerp(a,b,t);
                var tangent=(b-a).normalized;
                u=Vector3.ProjectOnPlane(u,tangent).normalized;
                var v=Vector3.Cross(tangent,u);
                float width=radius*(.62f+.62f*Mathf.Sin(t*Mathf.PI)-.61f*t);
                for(int j=0;j<7;j++)
                {
                    float angle=2*Mathf.PI*j/7;
                    next[j]=center+(u*Mathf.Cos(angle)+v*(.77f*Mathf.Sin(angle)))*width;
                }
                if(i>0) for(int j=0;j<7;j++)
                {
                    int k=(j+1)%7;
                    Vector3 normal=next[j]+next[k]-center*2;
                    Face(prev[j],prev[k],next[k],Hair,normal);
                    Face(prev[j],next[k],next[j],Hair,normal);
                }
                (prev,next)=(next,prev);
            }
        }
        public void Rod(Vector3 a,Vector3 b,float radius,int paint,float end=-1)
        {
            Vector3 d=(b-a).normalized;
            Vector3 u=Vector3.Cross(d,Mathf.Abs(d.y)>.95f?Vector3.right:Vector3.up).normalized;
            Tube(a,b,u,Vector3.Cross(d,u),radius,end<0?radius:end,paint,6);
        }
        public void Ring(Vector3 a,float height,float x,float z,float start,float end,int paint,int count)
            => Tube(a,a+Vector3.up*height,Vector3.right*x,Vector3.forward*z,start,end,paint,count);
        public void Bead(Vector3 a,Vector3 r,int paint)
        {
            for (int j=0;j<5;j++)
            {
                float t=Mathf.PI*(j/5f-.5f), next=t+Mathf.PI/5;
                Ring(a+Vector3.up*(Mathf.Sin(t)*r.y),(Mathf.Sin(next)-Mathf.Sin(t))*r.y,r.x,r.z,
                    Mathf.Cos(t),Mathf.Cos(next),paint,9);
            }
        }
        public Mesh Finish()
        {
            var mesh = new Mesh();
            mesh.SetVertices(pos);
            mesh.SetUVs(0,uv);
            var indices=new int[pos.Count];
            for(int i=0;i<indices.Length;i++) indices[i]=i;
            mesh.triangles=indices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            pos.Clear(); uv.Clear();
            return mesh;
        }
    }

    // Reproject a categorical field onto each model's existing UV atlas.
    static Texture2D BakeMap(string id,Vector2[] uv,int[] indices,Vector3[] points,Func<Vector3,Color32> sample)
    {
        const int size=1024;
        var pixels=new Color32[size*size];
        var valid=new bool[pixels.Length];
        float Cross(Vector2 a,Vector2 b) => a.x*b.y-a.y*b.x;
        for(int i=0;i<indices.Length;i+=3)
        {
            int a=indices[i],b=indices[i+1],c=indices[i+2];
            Vector2 p=uv[a]*size,q=uv[b]*size,r=uv[c]*size;
            Vector2 min=Vector2.Max(Vector2.zero,Vector2.Min(p,Vector2.Min(q,r)));
            Vector2 max=Vector2.Min(Vector2.one*size,Vector2.Max(p,Vector2.Max(q,r)));
            float det=Cross(q-p,r-p);
            if(Mathf.Abs(det)<.0001f) continue;
            for(int y=(int)min.y;y<max.y;y++)
            for(int x=(int)min.x;x<max.x;x++)
            {
                Vector2 v=new Vector2(x+.5f,y+.5f)-p;
                float j=Cross(v,r-p)/det,k=Cross(q-p,v)/det;
                if(j<0 || k<0 || j+k>1) continue;
                pixels[y*size+x]=sample(points[a]*(1-j-k)+points[b]*j+points[c]*k);
                valid[y*size+x]=true;
            }
        }
        int[] adjacent={1,-1,size,-size};
        for(int pass=0;pass<3;pass++)
        {
            var filled=(bool[])valid.Clone();
            for(int i=size+1;i<pixels.Length-size-1;i++)
                if(!valid[i]) foreach(int j in adjacent)
                    if(valid[i+j]) { pixels[i]=pixels[i+j]; filled[i]=true; break; }
            valid=filled;
        }
        string path=Folder+id+"Regions.png";
        var tex=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
        tex.SetPixels32(pixels);
        tex.Apply();
        File.WriteAllBytes(path,tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);
        importer.sRGBTexture=false;
        importer.alphaIsTransparency=false;
        importer.textureCompression=TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
