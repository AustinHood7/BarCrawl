using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor.SceneManagement;

public static class PaintedWardrobeStudio
{
    static readonly string[] Models = { "Frat21", "Denim", "Bomber" };

    [MenuItem("BarCrawl/Art/Wardrobe portraits")]
    static void Portraits()
    {
        if (EditorApplication.isPlaying) return;
        var scene = EditorSceneManager.NewPreviewScene();
        GameObject Node(string label)
        {
            var go = new GameObject(label);
            SceneManager.MoveGameObjectToScene(go,scene);
            return go;
        }
        try
        {
            var cam = Node("Portrait").AddComponent<Camera>();
            cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            cam.scene = scene;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.14f,.13f,.18f);
            cam.orthographic = true;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 8;
            void Lamp(Vector3 euler, float power, Color color)
            {
                var l = Node("Softbox").AddComponent<Light>();
                l.type = LightType.Directional;
                l.transform.rotation = Quaternion.Euler(euler);
                l.intensity = power;
                l.color = color;
            }
            Lamp(new Vector3(28,150,0),1.65f,new Color(1,.88f,.74f));
            Lamp(new Vector3(10,225,0),0.73f,new Color(.8f,.84f,1));
            Lamp(new Vector3(15,25,0),1.7f,new Color(1,.74f,.5f));
            string report = "";
            foreach (var id in Models)
            {
                string path = id == "Frat21" ? "Assets/Characters/Frat21/Frat21.prefab" : $"Assets/Resources/NPC/{id}.prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
                var anim = go.GetComponentInChildren<Animator>();
                var skin = go.GetComponentInChildren<SkinnedMeshRenderer>();
                var head = anim.GetBoneTransform(HumanBodyBones.Head);
                var mesh = new Mesh();
                skin.BakeMesh(mesh);
                var points = mesh.vertices;
                for (int i=0;i<points.Length;i++) points[i] = skin.transform.TransformPoint(points[i]);
                report += $"{id} {skin.sharedMaterial.name} head={head.position:F4} rot={head.eulerAngles:F2} scale={head.lossyScale:F3} chest={anim.GetBoneTransform(HumanBodyBones.Chest).position:F4}\n";
                for (float y=1.27f;y<1.96f;y+=0.02f)
                {
                    Bounds b = default;
                    int count = 0;
                    foreach (var p in points)
                        if (Mathf.Abs(p.y-y)<0.01f && Mathf.Abs(p.x)<0.31f)
                        {
                            if (count++ == 0) b.center=p;
                            b.Encapsulate(p);
                        }
                    if (count>0) report += $"{y:F2} x {b.min.x:F3} {b.max.x:F3} z {b.min.z:F3} {b.max.z:F3}\n";
                }
                Object.DestroyImmediate(mesh);
                void Shoot(string suffix, float yaw, float center, float span)
                {
                    cam.orthographicSize=span/2;
                    cam.transform.rotation = Quaternion.Euler(0,180+yaw,0);
                    cam.transform.position = Vector3.up*center - cam.transform.forward*3;
                    var prev=RenderTexture.active;
                    var rt=RenderTexture.GetTemporary(600,600,24);
                    cam.targetTexture=rt;
                    cam.Render();
                    RenderTexture.active=rt;
                    var tex=new Texture2D(600,600,TextureFormat.RGB24,false);
                    tex.ReadPixels(new Rect(0,0,600,600),0,0);
                    File.WriteAllBytes($"Logs/ward-{id}-{suffix}.png",tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    cam.targetTexture=null;
                    RenderTexture.active=prev;
                    RenderTexture.ReleaseTemporary(rt);
                }
                Shoot("front",0,1.60f,.60f);
                Shoot("side",90,1.60f,.60f);
                Shoot("body",0,.95f,2f);
                Shoot("plain",0,1.465f,.97f);
                var outfit = PaintedOutfit.Attach(anim);
                if (outfit)
                {
                    var look = new PlayerAppearance { valid=true, hair=1, hairColor=4, accessory=2, top=2, topColor=1,
                        bottomColor=4, eyes=1, glasses=1 };
                    outfit.Apply(look);
                    var fit=new Mesh();
                    skin.BakeMesh(fit);
                    // Force the baked pose into the same render frame in Edit Mode.
                    var frozen = Node("Fitted");
                    frozen.transform.SetParent(skin.transform,false);
                    frozen.AddComponent<MeshFilter>().sharedMesh=fit;
                    var proxy=frozen.AddComponent<MeshRenderer>();
                    proxy.sharedMaterial=skin.sharedMaterial;
                    skin.enabled=false;
                    var block=new MaterialPropertyBlock();
                    void Refresh()
                    {
                        skin.GetPropertyBlock(block,0);
                        proxy.SetPropertyBlock(block);
                    }
                    Refresh();
                    Shoot("quiff",0,1.60f,.72f);
                    Shoot("chain",0,1.05f,1.94f);
                    Shoot("wire",68,1.56f,.76f);
                    look.hat=1; look.glasses=2; look.accessory=1; look.top=1; look.topColor=5; look.hairColor=1;
                    outfit.Apply(look);
                    Refresh();
                    Shoot("knit",0,1.50f,1);
                    Shoot("sun",76,1.52f,.81f);
                    look.hat=2; look.glasses=0; look.accessory=0; look.top=0; look.topColor=6; look.hairColor=3;
                    outfit.Apply(look);
                    Refresh();
                    Shoot("bucket",28,1.53f,.93f);
                    look.hat=0; look.hair=2; look.hairColor=5;
                    outfit.Apply(look);
                    Refresh();
                    Shoot("bun",0,1.52f,1.04f);
                    int n = System.Array.IndexOf(Models,id);
                    var styles = new[]
                    {
                        new PlayerAppearance {valid=true,hat=1,glasses=1,accessory=2,hairColor=1,topColor=2,eyes=2},
                        new PlayerAppearance {valid=true,hat=2,hairColor=3,top=2,topColor=1,eyes=3},
                        new PlayerAppearance {valid=true,hair=1,hairColor=1,glasses=2,topColor=5,accessory=1,top=1}
                    };
                    outfit.Apply(styles[n]);
                    Refresh();
                    Shoot("styled",0,1.465f,.97f);
                    Shoot("turn",-35,1.465f,.97f);
                    Object.DestroyImmediate(fit);
                }
                Object.DestroyImmediate(go);
            }
            File.WriteAllText("Logs/ward-fit.txt",report);
            Debug.Log("Wardrobe portraits done");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
