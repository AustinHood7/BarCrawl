using UnityEngine;
using System.Collections.Generic;

// Local display geometry. All dimensions in metres, pivot at the gripping hand.
internal sealed class WeaponModel
{
    readonly Transform model, stand, magazine, replacement;
    readonly WeaponKind kind;
    public WeaponKind Kind => kind;
    readonly Dictionary<string,Material> materials = new();
    Mesh wood;
    Material Finish(string hex, float metal=0, float glow=0)
    {
        if (materials.TryGetValue(hex,out var mat)) return mat;
        ColorUtility.TryParseHtmlString("#"+hex,out var color);
        mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) {name="Gear_"+hex,color=color};
        mat.SetFloat("_Metallic",metal);
        mat.SetFloat("_Smoothness",.46f);
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor",color.linear*(.24f+glow));
        CityPower.Follow(mat);
        materials.Add(hex,mat);
        return mat;
    }

    static Transform Root(string name,Transform parent)
    {
        Transform root = new GameObject(name).transform;
        root.SetParent(parent,false);
        return root;
    }

    static void Part(Transform root,Material mat,Vector3 at,Vector3 size,float tilt=0, bool round=false)
    {
        var go = GameObject.CreatePrimitive(round ? PrimitiveType.Cylinder : PrimitiveType.Cube);
        var collider = go.GetComponent<Collider>();
        collider.enabled = false;
        Object.Destroy(collider);
        go.transform.SetParent(root,false);
        go.transform.localPosition = at;
        go.transform.localRotation = Quaternion.Euler(tilt,0,0);
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
    }

    public WeaponModel(WeaponKind type, Transform parent, bool ammo=false)
    {
        kind = type;
        model = Root(type.ToString(),parent);
        stand = Root(type+" pickup",parent);
        var dark = Finish("17162B",.15f);
        var accent = Finish(type==WeaponKind.Bat ? "FF683B":"44ECFF",0,2.5f);
        var drum = CityPropLibrary.Load("Interior/Int_PDrum");
        if (drum != null && PaintedLook.Available)
        {
            var go = Object.Instantiate(drum.prefab,stand,false);
            go.transform.localPosition = new(0,-.685f,0);
            go.transform.localScale = new(.66f,1.02f,.66f);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) drum.Apply(r,_ => dark);
        }
        else Part(stand,dark,new(0,-.235f,0),new(.48f,.45f,.48f),0,true);
        Part(stand,accent,new(0,-.036f,0),new(.505f,.012f,.505f),0,true);
        if (drum == null) Part(stand,dark,new(0,-.015f,0),new(.5f,.012f,.5f),0,true);
        if (ammo)
        {
            model.name = "Ammo";
            Part(model,dark,new(0,-.04f,0),new(.34f,.16f,.19f));
            Part(model,accent,new(0,-.018f,0),new(.35f,.025f,.20f));
            for (int i=0;i<6;i++)
            {
                float x = (i-2.5f)*.05f;
                Part(model,Finish("FFAA42",.4f,.45f),new(x,.08f,0),new(.042f,.055f,.042f),0,true);
                Part(model,Finish("FF6735"),new(x,.147f,0),new(.033f,.014f,.033f),0,true);
            }
        }
        else if (type==WeaponKind.Bat)
        {
            const int sides = 20;
            var rings = new (float y,float radius)[]{(-.16f,0),(-.16f,.035f),(-.145f,.038f),(-.13f,.023f),
                (.12f,.021f),(.27f,.026f),(.48f,.043f),(.57f,.047f),(.737f,.047f),(.754f,.041f),(.76f,.025f),(.76f,0)};
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int j=0;j<rings.Length;j++)
                for (int i=0;i<sides;i++)
                {
                    float a = i*Mathf.PI*2/sides;
                    vertices.Add(new Vector3(Mathf.Cos(a)*rings[j].radius,rings[j].y,Mathf.Sin(a)*rings[j].radius));
                    if (j==0) continue;
                    int p = j*sides+i, q=j*sides+(i+1)%sides;
                    triangles.AddRange(new[]{p-sides,p,q,q,q-sides,p-sides});
                }
            wood = new Mesh {name="Turned maple"};
            wood.SetVertices(vertices);
            wood.SetTriangles(triangles,0);
            wood.RecalculateNormals();
            model.gameObject.AddComponent<MeshFilter>().sharedMesh = wood;
            model.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Finish("EAA05D");
            void Band(float y,float width,float radius,Material mat) =>
                Part(model,mat,new(0,y,0),new(radius*2,width*.5f,radius*2),0,true);
            for(int i=0;i<13;i++) Band(-.118f+i*.02f,.019f,.024f,dark);
            Band(.15f,.012f,.024f,accent);
            Band(.612f,.064f,.048f,Finish("8D202B"));
            Band(.57f,.009f,.048f,dark);
            Band(.657f,.012f,.048f,dark);
            Band(.70f,.009f,.048f,accent);
        }
        else
        {
            var steel = Finish("526079",.57f);
            var brass = Finish("E49D53",.35f);
            Part(model,dark,new(0,-.006f,-.012f),new(.059f,.173f,.081f),14);
            Part(model,Finish("8D4335"),new(0,-.014f,-.013f),new(.062f,.115f,.068f),14);
            Transform MakeMagazine(bool fresh)
            {
                var mag = Root(fresh ? "Spare magazine" : "Magazine",model);
                Part(mag,dark,Vector3.zero,new(.067f,.021f,.09f));
                Part(mag,steel,new(0,.078f,0),new(.041f,.14f,.062f));
                Part(mag,accent,new(0,.014f,0),new(.048f,.006f,.067f));
                for (int i=0;i<4;i++)
                    Part(mag,dark,new(0,.05f+i*.022f,-.016f),new(.043f,.008f,.009f));
                if (fresh) Part(mag,brass,new(0,.15f,0),new(.027f,.029f,.027f),90,true);
                return mag;
            }
            magazine = MakeMagazine(false);
            replacement = MakeMagazine(true);
            SetMagazine(0);
            Part(model,dark,new(0,.061f,.091f),new(.068f,.041f,.28f));
            Part(model,steel,new(0,.101f,.092f),new(.075f,.053f,.296f));
            Part(model,dark,new(0,.10f,.242f),new(.042f,.007f,.042f),90,true);
            Part(model,brass,new(0,.093f,.195f),new(.077f,.009f,.084f));
            for(int i=0;i<5;i++) Part(model,dark,new(0,.104f,-.041f+i*.014f),new(.077f,.04f,.006f),-12);
            for(int i=-1;i<=1;i+=2) Part(model,accent,new(i*.025f,.134f,-.04f),new(.012f,.014f,.012f));
            Part(model,accent,new(0,.136f,.219f),new(.011f,.019f,.015f));
            Part(model,dark,new(0,.012f,.096f),new(.023f,.065f,.013f),-10);
            Part(model,dark,new(0,-.016f,.06f),new(.021f,.012f,.075f));
            Part(model,brass,new(0,.025f,.052f),new(.015f,.036f,.012f),-20);
        }
    }

    public void Display(Vector3 position)
    {
        SetMagazine(0);
        stand.gameObject.SetActive(true);
        stand.position = position;
        model.gameObject.SetActive(true);
        model.SetPositionAndRotation(position + Vector3.up*((kind==WeaponKind.Bat?.23f:.19f)+.025f*Mathf.Sin(Time.time*3)),
            Quaternion.Euler(0,Time.time*45,kind==WeaponKind.Bat?18:0));
    }
    public static Vector3 HandToPivot(Pose pose) => pose.position + pose.rotation * new Vector3(-.025f,.025f,.076f);

    static float Ease(float t,float a,float b) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
    internal static float Window(float t,float a,float b,float c,float d) => Ease(t,a,b)*(1-Ease(t,c,d));

    // Slide along the grip until clear, then carry the old magazine down to the belt.
    // The returning hand follows the same path with the spare, pausing to align it.
    static Pose MagazinePose(float t)
    {
        float pull = Window(t,.20f,.33f,.70f,.805f);
        float belt = Window(t,.39f,.505f,.505f,.62f);
        var axis = Quaternion.Euler(14,0,0);
        Vector3 pos = new Vector3(0,-.094f,-.033f) - axis*Vector3.up*(.236f*pull);
        pos += new Vector3(.35f,-.19f,-.12f)*belt;
        return new Pose(pos,axis*Quaternion.Euler(0,0,38*belt));
    }

    internal static Pose SupportGrip(Pose gun,float t)
    {
        var mag = MagazinePose(t);
        var rotation = gun.rotation*mag.rotation;
        var wrist = HandToPivot(gun) + gun.rotation*mag.position + rotation*new Vector3(-.039f,-.019f,-.073f);
        return new Pose(wrist,rotation);
    }

    void SetMagazine(float t)
    {
        if (!magazine) return;
        bool fresh = t >= .505f && t < .8f;
        magazine.gameObject.SetActive(!fresh);
        replacement.gameObject.SetActive(fresh);
        var pose = MagazinePose(t);
        (fresh ? replacement : magazine).SetLocalPositionAndRotation(pose.position,pose.rotation);
    }

    public void Hold(Pose pose,float reload)
    {
        SetMagazine(reload);
        stand.gameObject.SetActive(false);
        model.gameObject.SetActive(true);
        model.SetPositionAndRotation(HandToPivot(pose),pose.rotation);
    }
    public void Hide() { stand.gameObject.SetActive(false); model.gameObject.SetActive(false); }
    public void Dispose()
    {
        if (model) Object.Destroy(model.gameObject);
        if (stand) Object.Destroy(stand.gameObject);
        if (wood) Object.Destroy(wood);
        foreach (var mat in materials.Values) Object.Destroy(mat);
    }
}
