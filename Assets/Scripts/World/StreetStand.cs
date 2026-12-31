using UnityEngine;
using TMPro;
using System.Collections.Generic;

// Local decoration only. The city light budget includes the small lamp over each counter.
internal sealed class StreetStand
{
    readonly Transform root,sign;
    readonly List<Material> finishes=new();
    readonly bool rivals;
    readonly Transform die,can;
    readonly Quaternion[] faces=new Quaternion[7];
    readonly TextMeshPro label;
    readonly string title;

    public StreetStand(NightManager.StreetStop stop,Transform parent)
    {
        title=stop.Name;
        rivals=stop.Kind==NightManager.StreetKind.Rivals;
        root=new GameObject(title).transform;
        root.SetParent(parent,false);
        root.SetPositionAndRotation(stop.Position,Quaternion.LookRotation(stop.Facing));
        Material Paint(Color color,float glow)
        {
            var m=new Material(Shader.Find("Universal Render Pipeline/Lit")) {color=color};
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor",color.linear*glow);
            CityPower.Follow(m);
            finishes.Add(m);
            return m;
        }
        var ink=Paint(new Color(.09f,.07f,.16f),.44f);
        var neon=Paint(stop.Tint,stop.Kind==NightManager.StreetKind.Vending ? 1.12f : 2.55f);
        void Part(Transform holder,Material mat,Vector3 pos,Vector3 size,bool cylinder=false)
        {
            var go=GameObject.CreatePrimitive(cylinder ? PrimitiveType.Cylinder : PrimitiveType.Cube);
            var col=go.GetComponent<Collider>();
            col.enabled=false;
            Object.Destroy(col);
            go.transform.SetParent(holder,false);
            go.transform.localPosition=pos;
            go.transform.localScale=size;
            go.GetComponent<Renderer>().sharedMaterial=mat;
        }
        sign=new GameObject("Marquee").transform;
        sign.SetParent(root,false);
        sign.localPosition=Vector3.up*(rivals ? 2.42f : 2.56f);
        if (stop.Role==CrewRole.Mugger) sign.gameObject.SetActive(false);   // he doesn't advertise
        var board=Paint(new Color(.27f,.14f,.08f),.4f);
        Part(sign,board,Vector3.zero,new(2.12f,.53f,.08f));
        foreach (int side in new[]{-1,1})
            Part(sign,neon,new(0,side*.25f,0),new(2.14f,.032f,.095f));
        label=new GameObject("Name").AddComponent<TextMeshPro>();
        label.transform.SetParent(sign,false);
        label.transform.localPosition=new Vector3(0,0,-.06f);
        label.rectTransform.sizeDelta=new Vector2(2.04f,.45f);
        label.font=UIKit.Font(UIKit.Face.Sign);
        label.fontSize=3.6f;
        label.alignment=TextAlignmentOptions.Center;
        label.color=Color.Lerp(stop.Tint,UIKit.Text,.4f);
        label.text=title;
        if (rivals) return;
        bool food=stop.Kind==NightManager.StreetKind.Food;
        var body=Paint(food ? new Color(.88f,.25f,.09f) : new Color(.34f,.16f,.58f),.45f);
        var cream=Paint(new Color(1,.81f,.48f),.47f);
        var lamp=new GameObject("Counter lamp").AddComponent<Light>();
        lamp.transform.SetParent(root,false);
        lamp.transform.localPosition=new Vector3(0,1.89f,.31f);
        lamp.type=LightType.Point;
        lamp.range=3.6f;
        lamp.color=Color.Lerp(stop.Tint,Color.white,.6f);
        lamp.intensity=2.5f;
        CityLightCuller.Register(lamp);
        if (stop.Kind==NightManager.StreetKind.Vending)
        {
            lamp.transform.localPosition=new Vector3(0,1.56f,1.28f);
            lamp.intensity=.52f;
            var red=Paint(new Color(.94f,.09f,.22f),.52f);
            var blue=Paint(new Color(.05f,.34f,.57f),.5f);
            Part(root,ink,new(0,1.08f,0),new(1.38f,2.16f,.78f));
            foreach (int side in new[]{-1,1})
            {
                Part(root,blue,new(.67f*side,1.1f,0),new(.09f,2.08f,.81f));
                Part(root,neon,new(.67f*side,1.13f,.41f),new(.025f,1.98f,.026f));
                Part(root,neon,new(.724f*side,1.77f,0),new(.021f,.048f,.77f));
                var badge=new GameObject("Mystery label").AddComponent<TextMeshPro>();
                badge.transform.SetParent(root,false);
                badge.transform.localPosition=new Vector3(.725f*side,1.14f,0);
                badge.transform.localRotation=Quaternion.Euler(0,-90*side,0);
                badge.rectTransform.sizeDelta=new Vector2(.76f,1.3f);
                badge.font=label.font;
                badge.fontSize=10;
                badge.color=stop.Tint;
                badge.alignment=TextAlignmentOptions.Center;
                badge.text="?";
            }
            Part(root,red,new(0,1.96f,.41f),new(1.22f,.24f,.05f));
            for (int row=0;row<3;row++)
            {
                float y=.84f+row*.34f;
                Part(root,blue,new(-.14f,y,.43f),new(.91f,.062f,.17f));
                for (int col=0;col<4;col++)
                {
                    float x=-.46f+.21f*col;
                    Part(root,(row+col)%2==0 ? red : blue,new(x,y+.16f,.446f),new(.15f,.124f,.15f),true);
                    Part(root,cream,new(x,y+.285f,.446f),new(.143f,.01f,.143f),true);
                    Part(root,neon,new(x,y+.13f,.446f),new(.154f,.015f,.154f),true);
                }
            }
            Part(root,neon,new(.452f,1.6f,.41f),new(.205f,.19f,.05f));
            for (int j=0;j<6;j++) Part(root,cream,new(.4f+.1f*(j%2),1.35f-.11f*(j/2),.426f),new(.065f,.062f,.052f));
            Part(root,blue,new(0,.46f,.42f),new(1.04f,.41f,.12f));
            Part(root,ink,new(0,.46f,.49f),new(.95f,.32f,.06f));
            Part(root,neon,new(0,.28f,.49f),new(.96f,.026f,.05f));
            can=new GameObject("Dispensed can").transform;
            can.SetParent(root,false);
            Part(can,red,Vector3.zero,new(.16f,.123f,.16f),true);
            Part(can,neon,Vector3.zero,new(.165f,.035f,.165f),true);
            can.localRotation=Quaternion.Euler(0,0,90);
            can.gameObject.SetActive(false);
            return;
        }
        if (stop.Kind==NightManager.StreetKind.Dice)
        {
            var felt=Paint(new Color(.04f,.45f,.29f),.5f);
            var ivory=Paint(new Color(1,.93f,.76f),.65f);
            var chip=Paint(new Color(.95f,.09f,.21f),.5f);
            lamp.intensity=.85f;
            for (int x=-1;x<=1;x+=2)
            for (int z=-1;z<=1;z+=2)
                Part(root,ink,new(x*.65f,.43f,z*.29f),new(.12f,.86f,.12f));
            Part(root,ink,new(0,.89f,0),new(1.77f,.2f,.96f));
            Part(root,neon,new(0,.87f,0),new(1.78f,.026f,.97f));
            Part(root,felt,new(0,1,0),new(1.62f,.04f,.84f));
            for (int stack=0;stack<4;stack++)
            for (int i=0;i<3+stack;i++)
                Part(root,i%2==0 ? chip : ivory,new((stack<2?-1:1)*(.5f+.17f*(stack%2)),1.037f+i*.033f,.05f),new(.145f,.016f,.145f),true);
            die=new GameObject("Street die").transform;
            die.SetParent(root,false);
            Part(die,ivory,Vector3.zero,Vector3.one*.245f);
            for (int n=1;n<=6;n++)
            {
                var side=new GameObject("Face "+n).transform;
                side.SetParent(die,false);
                side.localRotation=n switch {
                    1=>Quaternion.identity, 2=>Quaternion.Euler(0,90,0), 3=>Quaternion.Euler(-90,0,0),
                    4=>Quaternion.Euler(90,0,0), 5=>Quaternion.Euler(0,-90,0), _=>Quaternion.Euler(0,180,0) };
                faces[n]=Quaternion.Inverse(side.localRotation);
                for (int x=-1;x<=1;x++)
                for (int y=-1;y<=1;y++)
                {
                    bool pip=x==0 ? y==0 && n%2==1 : y==0 ? n==6 : n>=4 || n>=2 && x==y;
                    if (pip) Part(side,n==1 ? chip : ink,new(.072f*x,.072f*y,.124f),new(.039f,.039f,.005f));
                }
            }
            return;
        }
        Part(root,body,new(0,.58f,0),new(1.56f,.75f,.64f));
        Part(root,ink,new(0,.96f,0),new(1.73f,.1f,.75f));
        Part(root,neon,new(0,.87f,0),new(1.6f,.035f,.66f));
        for (int side=-1;side<=1;side+=2)
        {
            Part(root,ink,new(.69f*side,.13f,0),new(.19f,.13f,.43f),true);
            Part(root,ink,new(.76f*side,1.57f,-.23f),new(.055f,1.4f,.055f));
        }
        for (int i=-4;i<=4;i++)
        {
            var stripe=i%2==0 ? body : food ? cream : ink;
            Part(root,stripe,new(i*.21f,2.16f,0),new(.21f,.13f,1.24f));
            Part(root,stripe,new(i*.21f,2.06f,.56f),new(.21f,.15f,.09f));
        }
        Part(root,neon,new(0,2.08f,0),new(1.5f,.04f,.24f));
        if (food)
        {
            for (int i=0;i<3;i++) Part(root,cream,new(-.29f,1.06f+i*.078f,0),new(.66f,.057f,.52f));
            Part(root,body,new(.47f,1.16f,0),new(.12f,.15f,.12f),true);
            Part(root,cream,new(.47f,1.35f,0),new(.045f,.05f,.045f),true);
        }
        else for (int i=-2;i<=2;i++)
        {
            Part(root,i%2==0 ? neon : cream,new(i*.245f,1.14f,0),new(.16f,.135f,.16f),true);
            Part(root,ink,new(i*.245f,1.30f,0),new(.13f,.038f,.13f),true);
        }
    }

    public void Draw(NightManager.StreetStop stop,double now)
    {
        bool used=stop.Used;
        var cam=Camera.main;
        bool visible=cam && (cam.transform.position-root.position).sqrMagnitude<65*65 && !(used && rivals);
        if (root.gameObject.activeSelf!=visible) root.gameObject.SetActive(visible);
        if (!visible) return;
        Vector3 forward=sign.position-cam.transform.position;
        forward.y=0;
        if (forward.sqrMagnitude>.01f) sign.rotation=Quaternion.LookRotation(forward);
        float t=used ? Mathf.Clamp01((float)(now-stop.PlayedAt)/.68f) : 0;
        if (die)
        {
            float arc=4*t*(1-t);
            die.localPosition=new Vector3(.18f*Mathf.Sin(t*Mathf.PI*2),1.145f+.48f*arc,.18f);
            var end=used ? faces[stop.Roll] : faces[5];
            die.localRotation=Quaternion.Euler(-90+720*t,360*t+25,0)*end;
        }
        if (can)
        {
            can.gameObject.SetActive(used);
            can.localPosition=new Vector3(0,.37f+.25f*(1-t*t),.54f);
        }
        label.text=!used ? title : stop.Roll==0 ? "SOLD OUT" : t<1 ? "..." : stop.Result;
    }

    public void Hide() { if (root) root.gameObject.SetActive(false); }
    public void Dispose()
    {
        if (root) Object.Destroy(root.gameObject);
        foreach (var mat in finishes) Object.Destroy(mat);
    }
}
