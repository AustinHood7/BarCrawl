using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Bakes each painted body's dye masks, face coordinates and materials. The meshes (garments, hair, hats,
// glasses, neckwear) come from ArtSource/Wardrobe/tailor.py through Assets/Resources/Fitted.
static class PaintedKitBuilder
{
    const string Folder = "Assets/Resources/PaintedKit/";
    // Same order as the pigments in ArtSource/Wardrobe/extras.py.
    static readonly string[] Pigments = { "211c28","ce8b39","f3d6a3","a13737","365153","282136","88402c" };

    [MenuItem("BarCrawl/Art/Bake painted wardrobe")]
    static void Bake()
    {
        if (EditorApplication.isPlaying) return;
        foreach (string id in new[]{"Frat21","Denim","Bomber","Regular"})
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
        bool regular=id=="Regular", frat = id == "Frat21", denim = id == "Denim";
        var skin = anim.GetComponentInChildren<SkinnedMeshRenderer>();
        var mesh = new Mesh();
        skin.BakeMesh(mesh);
        var points = mesh.vertices;
        for (int i=0;i<points.Length;i++) points[i] = skin.transform.TransformPoint(points[i]);
        // The zones below are measured on the original sculpt. natural.py stores those coordinates beside the calmer shape.
        var restXZ = mesh.uv2; var restY = mesh.uv3;
        if (restXZ.Length==points.Length && restY.Length==points.Length)
        {
            float same=0, mirrored=0;
            for (int i=0;i<points.Length;i++) { same+=Mathf.Abs(points[i].x-restXZ[i].x); mirrored+=Mathf.Abs(points[i].x+restXZ[i].x); }
            float side = same<mirrored ? 1 : -1;
            for (int i=0;i<points.Length;i++) points[i]=new Vector3(side*restXZ[i].x,restXZ[i].y,-restY[i].x);
        }
        else Debug.LogWarning(id+": no original coordinates, run ArtSource/Wardrobe/natural.py");
        var uv = mesh.uv;
        var tris = mesh.triangles;
        Object.DestroyImmediate(mesh);
        float eyeY = regular ? 1.565f : frat ? 1.528f : denim ? 1.536f : 1.643f;
        float gap = regular ? .047f : frat ? .041f : denim ? .033f : .042f;
        float cx = frat ? .006f : 0;
        float front = regular ? .205f : frat ? .103f : denim ? .128f : .086f;
        float tilt = frat ? -.070f : 0;

        // Classify actual texels in bind space so articulation cannot move a dye boundary.
        Color32 Zone(Vector3 p,Color paint)
        {
            float x = Mathf.Abs(p.x-cx), y = p.y, z=p.z;
            float dx = (x-gap)/(denim ? .014f : .016f);
            float dy = (y-eyeY-tilt*p.x)/.014f;
            if (z > front-.058f && dx*dx+dy*dy < 1f)
                return new Color32(0,0,0,255);
            float red=paint.r, green=paint.g, blue=paint.b;
            bool hair = regular ? y>1.51f && red<green*1.30f && (y>1.708f || z<.023f || x>.109f && y>1.595f) : frat ? y>1.42f && (x>.09f && z>-.16f && y>1.51f || z<-.06f && y<1.51f && x<.112f)
                : denim ? y>1.415f && (x>.078f || y>1.603f || z<-.039f || y>1.55f && red>green*1.85f && red>.16f)
                : y>1.744f || (y>1.708f && z<.02f);
            if (hair) return new Color32(255,0,0,0);
            // Dye the garment, not what is under it: the paint tells jacket from tee and shirt from vest.
            bool top = regular ? y>.735f && y<1.56f && x<.42f && blue>red*.93f && red<.62f
                : frat ? y>.79f && y<1.44f && x<.40f && (y>.90f || blue>red)
                : denim ? y>1.10f && y<1.445f && x<.36f && blue>red*1.06f
                : y>.93f && y<1.50f && x<.40f && red>green*1.32f && red>blue*1.9f;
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
            float waist = regular ? .757f : frat ? .90f : denim ? 1.125f : 1.045f;
            if (y<waist && y>(frat ? .665f : .265f)) return new Color32(0,0,255,0);
            return default;
        }
        var art=new Texture2D(2,2);
        art.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(skin.sharedMaterial.GetTexture("_BaseMap"))));
        var regions = BakeMap(id,uv,tris,points,art,Zone);
        // Rest-space coordinates survive skinning and facial blend shapes. Encode only the front of the head.
        Color32 FaceUV(Vector3 p,Color paint)
        {
            float x=p.x-(frat?.006f:0);
            float y=eyeY+tilt*p.x-p.y;
            if (Mathf.Abs(x)>.117f || y<-.06f || y>.17f || p.z<-.015f) return default;
            float half=regular ? .098f : denim?.065f:.086f;
            float mouth=regular ? .096f : frat?.087f:denim?.058f:.075f;
            return new Color(.5f+x/(4*half),.22f+y/(3*mouth),Mathf.InverseLerp(-.012f,.051f,p.z),1);
        }
        var faceMap=BakeMap(id+"Face",uv,tris,points,art,FaceUV);
        Object.DestroyImmediate(art);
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
        kit.body.SetTexture("_FaceMap",faceMap);
        var palette=Add(new Texture2D(Pigments.Length,1,TextureFormat.RGBA32,false),"Pigments");
        palette.filterMode=FilterMode.Point;
        palette.wrapMode=TextureWrapMode.Clamp;
        palette.SetPixels(Array.ConvertAll(Pigments,Paint));
        palette.Apply();
        kit.trim=Add(new Material(shader),id+" Trim");
        kit.trim.SetTexture("_BaseMap",palette);
        kit.trim.SetFloat("_Trim",1);
        kit.trim.EnableKeyword("_TRIM");
        kit.originalHair=Paint(regular ? "67564a" : frat ? "d59752" : denim ? "bb4725" : "382822");

        EditorUtility.SetDirty(kit);
    }

    // Reproject a categorical field onto each model's existing UV atlas.
    static Texture2D BakeMap(string id,Vector2[] uv,int[] indices,Vector3[] points,Texture2D art,Func<Vector3,Color,Color32> sample)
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
                pixels[y*size+x]=sample(points[a]*(1-j-k)+points[b]*j+points[c]*k,
                    art.GetPixelBilinear((x+.5f)/size,(y+.5f)/size));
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
        byte[] png=tex.EncodeToPNG();
        // Unity can still hold the old file mapped: leave an unchanged mask alone and wait for the rest.
        if(!File.Exists(path) || !System.MemoryExtensions.SequenceEqual<byte>(File.ReadAllBytes(path),png))
            for(int tries=0;;tries++)
                try { File.WriteAllBytes(path,png); break; }
                catch(IOException) when(tries<20)
                {
                    System.GC.Collect();
                    System.GC.WaitForPendingFinalizers();
                    System.Threading.Thread.Sleep(100);
                }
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
