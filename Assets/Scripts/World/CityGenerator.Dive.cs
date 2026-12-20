using UnityEngine;

public partial class CityGenerator
{
    internal Material PintMaterial { get; private set; }

    // Fixed local layout. No draws from the city RNG. All decor joins the city static batches.
    void DressDive(Transform row, float cx, float width, float depth, float bar, Material oak,
        Material dark, Material iron, Material bulb)
    {
        float half = width * .5f, back = .25f - depth, mid = bar * .56f;
        PintMaterial = Mat(new Color(.86f,.39f,.075f),.78f,new Color(.19f,.055f,.008f));
        var felt = Mat(new Color(.04f,.29f,.22f),.14f);
        var brass = Mat(new Color(.69f,.41f,.16f),.66f);
        var amber = Mat(new Color(.8f,.34f,.09f),.45f,new Color(2.6f,.61f,.09f));
        var mint = Mat(new Color(.12f,.65f,.4f),.45f,new Color(.06f,.76f,.35f));
        var cherry = Mat(new Color(.44f,.04f,.087f),.36f,new Color(2.4f,.05f,.18f));
        var ink = Mat(new Color(.045f,.035f,.064f),.25f);
        var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        if (!_batches.TryGetValue(row, out var materials)) _batches[row] = materials = new();
        void Block(string name,float x,float y,float z,float w,float h,float d,Material m,bool solid=false,float angle=0)
        {
            Vector3 pos = new(cx+x,y,z), size = new(w,h,d);
            if (!materials.TryGetValue(m, out var batch)) materials[m] = batch = new();
            batch.Add(new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(pos,Quaternion.AngleAxis(angle,Vector3.forward),size) });
            if (solid) ColliderBox(row,pos,size);
        }
        void Letter(string text,float x,float y,float z,float w,float h,Color tint,float yaw=180f)
        {
            var sign = SignText(row,text,new(cx+x,y,z),new(w,h),tint);
            if (sign) sign.transform.localRotation = Quaternion.Euler(0,yaw,0);
        }
        // Low beams, picture rails, wall lights and a pair of high-contrast backbar landmarks.
        for (float z=-1.2f; z>back; z-=3.7f)
        {
            Block("Crossbeam",0,3.04f,z,width,.16f,.19f,dark);
            foreach (int side in new[]{-1,1})
            {
                Block("Pilaster",side*(half-.07f),1.52f,z,.14f,3,.2f,dark);
                Block("Sconce",side*(half-.18f),2.15f,z,.11f,.42f,.18f,iron);
                Block("Opal",side*(half-.25f),2.15f,z,.06f,.29f,.14f,amber);
            }
        }
        foreach (int side in new[]{-1,1})
        {
            Block("Rail",side*(half-.07f),1.07f,-depth/2,.14f,.09f,depth-.5f,oak);
            Block("Brass",side*(half-.13f),1.08f,-depth/2,.022f,.023f,depth-.5f,brass);
            float x = side * (half-.07f);
            Block("League frame",x,1.97f,-3.1f,.12f,1.33f,1.25f,oak);
            Block("Print",x-side*.08f,1.97f,-3.1f,.06f,1.2f,1.12f,ink);
            Letter(side>0 ? "POOL\n<size=165%>8</size>\nTUESDAYS" : "LIVE\n<size=130%>BLUES</size>\nFRIDAYS",
                x-side*.12f,1.97f,-3.1f,.94f,1.07f,new Color(.91f,.54f,.23f),side*90);
        }
        float offset = (half + .84f)*.5f, span = Mathf.Min(2.4f,half-1.05f);
        Block("Neon backing",offset,2.46f,back+.05f,span,.74f,.095f,ink);
        Letter("<i>THE DIVE</i>",offset,2.46f,back+.12f,span-.13f,.55f,new Color(.1f,.63f,.37f));
        Block("Underline",offset,2.18f,back+.12f,span*.77f,.018f,.02f,mint);
        Block("Scoreboard",-offset,2.44f,back+.05f,span,.94f,.095f,oak);
        Block("Chalk",-offset,2.44f,back+.11f,span-.1f,.83f,.04f,ink);
        Letter("POOL LEAGUE\nHOME   7   /   5   AWAY",-offset,2.44f,back+.15f,span-.18f,.72f,new Color(.39f,.25f,.13f));
        // A pair of shaded amber lamps bookend the counter.
        for (int side=-1; side<=1; side+=2)
        {
            float x = side * (Mathf.Min(width-1.6f,5.6f)*.5f-.21f);
            Block("Foot",x,1.13f,bar,.19f,.042f,.19f,brass);
            Block("Stem",x,1.25f,bar,.045f,.22f,.045f,brass);
            Block("Glass",x,1.37f,bar,.21f,.18f,.21f,amber);
            Block("Shade",x,1.48f,bar,.26f,.05f,.26f,dark);
        }
        Block("Counter glow",0,1.01f,bar+.43f,Mathf.Min(width-1.7f,5.45f),.024f,.035f,amber);

        // One sagging string, paid for as static geometry with no extra light components.
        float wireZ = mid + 1.9f;
        int lamps = Mathf.Clamp(Mathf.RoundToInt(width / .56f), 10, 25);
        float step = width / lamps;
        for (int i = 0; i < lamps; i++)
        {
            float x = -.5f*width + (i+.5f)*step;
            float y = 2.65f + .34f*x*x/(half*half);
            float angle = Mathf.Atan(.68f*x/(half*half))*Mathf.Rad2Deg;
            Block("Cord",x,y,wireZ,step+.02f,.018f,.018f,iron,false,angle);
            Block("Socket",x,y-.04f,wireZ,.04f,.09f,.04f,dark);
            Block("Filament",x,y-.105f,wireZ,.057f,.076f,.057f,i%6==2 ? brass : amber);
        }

        // Keep a clear central walk to the bartender even in the narrowest eligible lot.
        if (width >= 6f)
        {
            float pool = half-1.25f;
            Block("Billiards",pool,.73f,mid,1.32f,.23f,2.46f,dark,true);
            Block("Baize",pool,.852f,mid,1.17f,.03f,2.31f,felt);
            foreach (int side in new[]{-1,1})
            {
                Block("Cushion",pool+.615f*side,.88f,mid,.1f,.095f,2.46f,oak);
                Block("End rail",pool,.88f,mid+1.19f*side,1.18f,.095f,.1f,oak);
                Block("Trestle",pool,.33f,mid+.83f*side,.99f,.63f,.19f,dark);
                for (int k=-1;k<=1;k++)
                    Block("Pocket",pool+.56f*side,.923f,mid+k*1.12f,.112f,.02f,.112f,ink);
                PatronSpot(row,new(cx+pool,.03f,mid+side*1.72f),Vector3.back*side,200);
            }
            for(int i=0;i<7;i++)
                Prim(PrimitiveType.Sphere,"Ball",row,new(cx+pool+.32f*Mathf.Sin(i*4),.899f,mid-.82f+.24f*i),
                    Vector3.one*.066f, i==0?bulb:i==4?ink:i%2==0?brass:cherry,false);
            Block("Pool lamp",pool,2.33f,mid,.61f,.24f,1.72f,felt);
            Block("Pool diffuser",pool,2.202f,mid,.54f,.027f,1.63f,mint);
            for(int i=-1;i<=1;i+=2) Block("Chain",pool,2.76f,mid+i*.55f,.018f,.84f,.018f,iron);

            float j = -half+.37f;
            Block("Jukebox",j,.85f,mid,.61f,1.65f,1.14f,dark,true);
            Block("Grille",j+.31f,.83f,mid,.05f,1.44f,.96f,ink);
            for(int i=-3;i<=3;i++) Block("Slat",j+.35f,.62f,mid+i*.11f,.03f,.76f,.028f,brass);
            for(int i=-1;i<=1;i+=2) Block("Tube",j+.35f,.87f,mid+i*.51f,.068f,1.49f,.06f,cherry);
            Block("Song list",j+.35f,1.32f,mid,.04f,.34f,.84f,amber);
            Block("Marquee",j+.32f,1.68f,mid,.08f,.19f,1.1f,iron);
            Letter("HI • FI",j+.37f,1.68f,mid,.77f,.16f,new Color(.32f,.73f,.59f),-90f);
            Block("Selector",j+.385f,1.07f,mid,.05f,.04f,.81f,mint);
            float dance = cx-half+1.46f;
            PatronSpot(row,new(dance,.03f,mid+.81f),new(.36f,0,-1),201);
            PatronSpot(row,new(dance,.03f,mid-.87f),new(.34f,0,1),201);
            if(width>7.6f) PatronSpot(row,new(dance+1.03f,.03f,mid),Vector3.left,201);
        }
        else
        {
            // Rare narrow fallback lots still have room for a pair at each wall.
            for (int side=-1; side<=1; side+=2)
            {
                float x = cx + side*(half-.85f);
                PatronSpot(row,new(x,.03f,mid+.75f),Vector3.back,side>0 ? 201 : 200);
                PatronSpot(row,new(x,.03f,mid-.75f),Vector3.forward,side>0 ? 201 : 200);
            }
        }
        // Short-range, unshadowed lights go through the existing nearest-light budget.
        PointLight(row,"CounterLight",new(cx,2.28f,bar+.45f),new(1,.66f,.39f),5,5.3f);
        PointLight(row,"Bottle glow",new(cx+offset,2.08f,back+.95f),new(.16f,1,.63f),2.4f,3.7f);
        PointLight(row,"Pool green",new(cx+half-1.36f,1.85f,mid),new(.48f,1,.82f),3.3f,4.4f);
        PointLight(row,"Jukebox rose",new(cx-half+1.7f,2.54f,mid),new(1,.23f,.38f),4.4f,4.7f);
        PointLight(row,"Dance floor",new(cx,2.56f,mid+.95f),new(.55f,.52f,1),5.8f,5.6f);
        PointLight(row,"RoomLight",new(cx,2.39f,-3),new(1,.58f,.32f),7,6.2f);
    }
}
