#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

// Editor-only fitting room. All state belongs to this play session.
public class CharacterLab : MonoBehaviour
{
    const string Path = "Assets/Scenes/CharacterLab.unity";
    const string Previous = "BarCrawl.Lab.PreviousScene";
    [MenuItem("BarCrawl/Art/Character lab")]
    static void Launch()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(Path);
        if (!scene)
        {
            var blank = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            try
            {
                var root = new GameObject("Character lab");
                SceneManager.MoveGameObjectToScene(root,blank);
                root.AddComponent<CharacterLab>();
                if (!EditorSceneManager.SaveScene(blank,Path)) return;
            }
            finally { EditorSceneManager.CloseScene(blank,true); }
            scene = AssetDatabase.LoadAssetAtPath<SceneAsset>(Path);
        }
        if (!scene) return;
        SessionState.SetString(Previous,AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene) ?? "");
        EditorSceneManager.playModeStartScene=scene;
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    static void RestoreStartScene()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state!=PlayModeStateChange.EnteredEditMode && state!=PlayModeStateChange.EnteredPlayMode) return;
            string path=SessionState.GetString(Previous,"-");
            if (path=="-") return;
            EditorSceneManager.playModeStartScene=string.IsNullOrEmpty(path)?null:AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            SessionState.EraseString(Previous);
        };
    }

    static readonly string[] Models={"Frat21","Denim","Bomber","Regular"};
    static readonly string[] Clips={"Bind pose","Unarmed Walk Forward","Drunk Walk","Fast Run","Mutant Punch","Taking Punch","Soccer Trip"};
    static readonly string[] Lights={"Studio","Bar neon","Side light"};
    static readonly string[] Frames={"Full body","Face","Waist","Feet"};
    static readonly AppearanceSlot[] Slots={AppearanceSlot.Body,AppearanceSlot.Face,AppearanceSlot.Eyes,
        AppearanceSlot.Hair,AppearanceSlot.HairColor,AppearanceSlot.Beard,AppearanceSlot.Stubble,AppearanceSlot.Marks,AppearanceSlot.Hat,AppearanceSlot.HatColor,AppearanceSlot.Glasses,
        AppearanceSlot.Accessory,AppearanceSlot.Jacket,AppearanceSlot.Top,AppearanceSlot.TopColor,AppearanceSlot.Bottom,
        AppearanceSlot.BottomColor,AppearanceSlot.Shoes};
    static readonly string[] Labels={"Build","Face","Eyes","Hair","Hair dye","Facial hair","Stubble","Marks","Hat","Hat dye","Glasses","Neck","Shirt","Fabric","Top dye","Legwear","Leg dye","Shoes"};
    public int model, motion, lighting, framing;
    public float yaw, phase;
    public bool paused, fallen;
    public PlayerAppearance look=new PlayerAppearance{valid=true};
    Camera lens;
    Light key,fill,rim;
    GameObject actor;
    Animator anim;
    PaintedOutfit outfit;
    CharacterRagdoll doll;
    AnimationClip clip;
    PlayableGraph graph;
    AnimationClipPlayable player;
    int seed=12345;

    void Start()
    {
        lens=new GameObject("Studio camera",typeof(Camera)).GetComponent<Camera>();
        lens.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        lens.orthographic=true;
        lens.clearFlags=CameraClearFlags.SolidColor;
        lens.backgroundColor=new Color(.105f,.09f,.15f);
        var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.transform.position=Vector3.down*.05f;
        floor.transform.localScale=new Vector3(20,.1f,20);
        floor.GetComponent<Renderer>().enabled=false;
        Light Lamp(float x,float y)
        {
            var l=new GameObject("Lamp",typeof(Light)).GetComponent<Light>();
            l.type=LightType.Directional;
            l.transform.rotation=Quaternion.Euler(x,y,0);
            return l;
        }
        key=Lamp(28,150);fill=Lamp(10,225);rim=Lamp(15,25);
        Illuminate();
        Rebuild();
    }

    public void Illuminate()
    {
        key.intensity=lighting==2?.18f:1.65f;
        key.color=lighting==1?new Color(1,.11f,.32f):new Color(1,.88f,.74f);
        fill.intensity=lighting==0?.73f:1.85f;
        fill.color=lighting==1?new Color(.16f,.42f,1):new Color(.8f,.84f,1);
        fill.transform.rotation=Quaternion.Euler(10,lighting==2?265:225,0);
        rim.intensity=1.7f;
        rim.color=new Color(1,.7f,.42f);
    }

    void OnDestroy() { if(graph.IsValid()) graph.Destroy(); }

    public void Rebuild()
    {
        if(graph.IsValid()) graph.Destroy();
        if (fallen && doll) doll.GetUp();
        fallen=false;
        if(actor){actor.SetActive(false);Destroy(actor);}
        string path=model==0?"Assets/Characters/Frat21/Frat21.prefab":"Assets/Resources/NPC/"+Models[model]+".prefab";
        var source=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if(!source){Debug.LogError("Missing "+path);actor=null;return;}
        actor=Instantiate(source,Vector3.zero,Quaternion.identity);
        anim=actor.GetComponentInChildren<Animator>();
        anim.runtimeAnimatorController=null;
        anim.applyRootMotion=false;
        anim.cullingMode=AnimatorCullingMode.AlwaysAnimate;
        outfit=PaintedOutfit.Attach(anim);
        outfit.Apply(look);
        doll=anim.GetComponent<CharacterRagdoll>() ?? anim.gameObject.AddComponent<CharacterRagdoll>();
        clip=null;
        if(motion==0)return;
        foreach(var item in AssetDatabase.LoadAllAssetsAtPath("Assets/Characters/Mixamo/Animations/"+Clips[motion]+".fbx"))
            if(item is AnimationClip c && !c.name.StartsWith("__preview__")){clip=c;break;}
        if(!clip){Debug.LogError("Missing "+Clips[motion]);return;}
        graph=PlayableGraph.Create("Lab pose");
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        player=AnimationClipPlayable.Create(graph,clip);
        AnimationPlayableOutput.Create(graph,"Pose",anim).SetSourcePlayable(player);
        graph.Play();
        Sample();
    }

    void Sample()
    {
        player.SetTime(phase*clip.length);
        graph.Evaluate(0);
        actor.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
    }

    public void Fall()
    {
        if(fallen){Rebuild();return;}
        if(graph.IsValid())graph.Stop();
        doll.Limp(Vector3.right*.8f,Vector3.right);
        fallen=true;
    }

    void LateUpdate()
    {
        if (!actor) return;
        if(!fallen && clip)
        {
            if(!paused)phase=Mathf.Repeat(phase+Time.deltaTime/clip.length,1);
            Sample();
        }
        Vector3 center=Vector3.up*.95f;
        float size=1.10f;
        if(fallen){center=anim.GetBoneTransform(HumanBodyBones.Hips).position;size=1.55f;}
        else if(framing==1){center=anim.GetBoneTransform(HumanBodyBones.Head).position+Vector3.up*.115f;size=.38f;}
        else if(framing==2){center=anim.GetBoneTransform(HumanBodyBones.Hips).position;size=.46f;}
        else if(framing==3){center=Vector3.up*.23f;size=.36f;}
        float pane=PanelWidth;
        lens.rect=new Rect(0,0,1-pane/Screen.width,1);
        lens.orthographicSize=size*Mathf.Max(1,1/lens.aspect);
        lens.transform.rotation=Quaternion.Euler(fallen?24:0,180+yaw,0);
        lens.transform.position=center-lens.transform.forward*4;
    }

    float PanelWidth=>Mathf.Min(Screen.width*.48f,330*Screen.height/720f);
    void OnGUI()
    {
        if(!lens)return;
        float scale=PanelWidth/330;
        var old=GUI.matrix;
        GUI.matrix=Matrix4x4.TRS(new Vector3(Screen.width-PanelWidth,0,0),Quaternion.identity,Vector3.one*scale);
        GUI.DrawTexture(new Rect(0,0,330,Screen.height/scale),Texture2D.whiteTexture,ScaleMode.StretchToFill,false,0,new Color(.09f,.085f,.13f),0,0);
        var valueStyle=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontSize=14};
        valueStyle.normal.textColor=new Color(.95f,.84f,.64f);
        var heading=new GUIStyle(valueStyle){alignment=TextAnchor.MiddleLeft,fontStyle=FontStyle.Bold,fontSize=16};
        heading.normal.textColor=new Color(.47f,.9f,.83f);
        float y=10;
        bool Row(string label, string value,ref int index,int count)
        {
            GUI.Label(new Rect(15,y,85,22),label);
            int d=GUI.Button(new Rect(100,y,28,22),"<")?-1:0;
            GUI.Label(new Rect(130,y,155,22),value,valueStyle);
            if(GUI.Button(new Rect(286,y,28,22),">"))d=1;
            y+=25;
            if(d==0)return false;
            index=(index+count+d)%count;
            return true;
        }
        GUI.Label(new Rect(15,y,300,23),"BARCRAWL    /    CHARACTER LAB",heading);y+=28;
        if(Row("Model",Models[model],ref model,Models.Length))Rebuild();
        if(!actor){GUI.Label(new Rect(15,y,300,30),"Missing source prefab");GUI.matrix=old;return;}
        if(Row("Light",Lights[lighting],ref lighting,3))Illuminate();
        Row("Frame",Frames[framing],ref framing,4);
        GUI.Label(new Rect(15,y,90,24),"Orbit");
        yaw=GUI.HorizontalSlider(new Rect(102,y+6,210,20),yaw,-180,180);y+=28;
        if(Row("Pose",Clips[motion],ref motion,Clips.Length))Rebuild();
        if(GUI.Button(new Rect(15,y,90,23),paused?"Play":"Pause"))paused=!paused;
        float time=GUI.HorizontalSlider(new Rect(115,y+6,198,20),phase,0,1);
        if(time!=phase){paused=true;phase=time;}
        y+=30;
        if(GUI.Button(new Rect(15,y,300,26),fallen?"Stand up":"Ragdoll"))Fall();
        y+=36;
        for(int i=0;i<Slots.Length;i++)
        {
            var slot=Slots[i];
            int count=outfit.OptionCount(slot);
            int index=look.Get(slot)%count;
            if(Row(Labels[i],slot==AppearanceSlot.Hair && PaintedOutfit.HatOn(look)?"Under hat":outfit.OptionName(slot,index),ref index,count))
            {
                look.Set(slot,index);
                if(slot==AppearanceSlot.Hair)look.hat=0;
                outfit.Apply(look);
            }
        }
        if(GUI.Button(new Rect(15,y,145,28),"Shuffle "+seed)){look=PlayerAppearance.Random(seed++);outfit.Apply(look);}
        if(GUI.Button(new Rect(165,y,150,28),"Original")){look=new PlayerAppearance{valid=true};outfit.Apply(look);yaw=0;}
        GUI.matrix=old;
    }
}
#endif
