using UnityEngine;

public partial class CityGenerator
{
    internal Material PintMaterial { get; private set; }

    void BuildDrinkShelf(Transform row, float x, float z)
    {
        var shelf = new GameObject("Drink shelf").AddComponent<DiveDrinkShelf>();
        shelf.transform.SetParent(row,false);
        shelf.transform.localPosition = new Vector3(x,2.36f,z);
        DrinkShelf = shelf;

        var walnut = Mat(new(.27f,.14f,.075f),.35f);
        var dark = Mat(new(.065f,.045f,.035f),.25f);
        var brass = Mat(new(.48f,.30f,.13f),.35f);
        var normal = Mat(new(.10f,.075f,.047f),.28f);
        var selected = Mat(new(.14f,.37f,.25f),.32f,new(.09f,.24f,.14f));
        var pedestal = shelf.transform;
        Box("Shelf backing",pedestal,new(0,.04f,-.10f),new(2.30f,.63f,.08f),dark,false);
        Box("Shelf ledge",pedestal,new(0,-.105f,-.01f),new(2.31f,.07f,.30f),walnut,false);

        for (int i = 0; i < Drinks.Menu.Length; i++)
        {
            float offset = DiveDrinkShelf.Center(i);
            var info = Drinks.Get(Drinks.Menu[i]);
            var tile = Box("Price plaque",pedestal,new(offset,-.20f,.13f),new(.53f,.17f,.035f),normal,false);
            _static.Remove(tile); // Highlight changes the renderer material.
            shelf.SetPlaque(i,tile.GetComponent<Renderer>(),normal,selected);
            var label = SignText(pedestal,$"{info.Name}  ${info.Price}",new(offset,-.20f,.152f),
                new(.43f,.14f),new(1f,.76f,.46f));
            if (label)
            {
                label.fontSharedMaterial = TMPro.TMP_Settings.defaultFontAsset.material;
                label.color = new Color(1f,.82f,.57f);
            }
            float width = i == 1 ? .096f : .158f;
            float height = i == 1 ? .113f : .255f;
            var drink = i switch
            {
                0 => Mat(new(.8f,.38f,.08f),.56f,new(.22f,.08f,.013f)),
                1 => Mat(new(.56f,.24f,.10f),.56f,new(.20f,.07f,.02f)),
                2 => Mat(new(.70f,.18f,.26f),.56f,new(.19f,.035f,.065f)),
                _ => Mat(new(.30f,.63f,.69f),.58f,new(.058f,.19f,.23f))
            };
            Prim(PrimitiveType.Cylinder,info.Name,pedestal,new(offset,-.07f+height*.5f,.025f),
                new(width,height*.5f,width),drink,false);
            Prim(PrimitiveType.Cylinder,"Rim",pedestal,new(offset,-.07f+height,.025f),
                new(width+.012f,.009f,width+.012f),i == 0 ? Mat(new(.89f,.77f,.49f),.27f) : brass,false);
            if (i == 2)
                Box("Cocktail straw",pedestal,new(offset+.034f,.218f,.05f),new(.012f,.115f,.012f),brass,false);
        }
    }

    System.Func<string,Material> DiveFinish(System.Func<string,Material> fallback)
    {
        // Readable Blender meshes keep their slots through the shared row batcher.
        Material walnut = Mat(new(.79f,.54f,.37f),.42f,new(.034f,.011f,.004f),"Tex_DiveWalnut",1f);
        Material brass = Mat(new(.74f,.54f,.29f),.63f,new(.044f,.023f,.008f));
        Material copper = Mat(new(.49f,.305f,.158f),.49f,new(.021f,.008f,.003f));
        Material green = Mat(new(.075f,.32f,.27f),.34f,new(.006f,.026f,.018f));
        Material black = Mat(new(.071f,.053f,.049f),.34f);
        Material amber = Mat(new(1,.54f,.23f),.38f,new(1.8f,.64f,.13f));
        Material shade = Mat(new(.055f,.44f,.28f),.61f,new(.007f,.071f,.036f));
        Material paper = Mat(new(.8f,.67f,.48f),.18f);
        Material red = Mat(new(.42f,.064f,.035f),.44f);
        return slot => slot switch
        {
            "Walnut" => walnut, "Brass" => brass, "Copper" => copper, "Teal" => green,
            "Black" => black, "Amber" => amber, "Enamel" => shade, "Paper" => paper,
            "Claret" => red, "Glass" => fallback("BottleGreen"), "Edge" => fallback("Wood"),
            _ => fallback(slot)
        };
    }

    // Fixed local layout. No draws from the city RNG. All decor joins the city static batches.
    void DressDive(Transform row, float cx, float width, float depth, float bar, Material oak,
        Material dark, Material iron, Material bulb, System.Func<string,Material> finish)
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
        // Both doors are propped open. The handles sit outside the 1.8 m path.
        foreach (int side in new[]{-1,1})
        {
            float x = side*1.04f;
            KitAt(row,"Int_DiveDoor",new(cx+side*1.15f,.03f,-.688f),Quaternion.Euler(0,90-side*23,0),Vector3.one,finish);
            Block("Jamb",x,1.29f,-.12f,.205f,2.58f,.44f,finish("Walnut"));
            Block("Stop",side*.94f,1.28f,-.12f,.053f,2.56f,.49f,brass);
            Block("Plinth",x,.19f,-.12f,.27f,.38f,.5f,dark);
            Block("Capital",x,2.41f,-.12f,.28f,.19f,.53f,dark);
            KitAt(row,"Int_DiveLantern",new(cx+side*1.25f,1.84f,.14f),Face.Front,Vector3.one,finish);
            float window = (half-1.8f)*.5f;
            if (window*2f >= .6f)
            {
                float centre = side*(half+.9f)*.5f;
                Block("Sill",centre,.809f,-.13f,2*window+.18f,.1f,.45f,finish("Walnut"));
                Block("Transom",centre,2.14f,-.14f,2*window,.05f,.14f,dark);
                for(int i=-1;i<=1;i++) Block("Mullion",centre+i*window*.97f,1.65f,-.14f,.05f,1.7f,.14f,dark);
            }
        }
        // Recessed threshold and exterior doormat. Nothing raised across the walkable path.
        Block("Mat",0,.011f,.56f,1.79f,.015f,.87f,ink);
        for(int i=-5;i<=5;i++) Block("Rib",0,.022f,.56f+i*.067f,1.7f,.006f,.015f,dark);
        Block("Threshold",0,.027f,-.06f,1.8f,.024f,.18f,brass);
        Block("Lintel",0,2.57f,-.12f,2.42f,.22f,.56f,finish("Walnut"));
        Block("Cap",0,2.708f,-.12f,2.57f,.064f,.61f,brass);
        Block("Exit",0,2.58f,-.42f,.68f,.218f,.06f,ink);
        Letter("EXIT",0,2.58f,-.461f,.54f,.17f,new(.21f,.83f,.5f),0);
        Block("Open",0,2.58f,.18f,1.04f,.217f,.064f,ink);
        Letter("OPEN  •  21+",0,2.58f,.22f,.94f,.17f,new(.97f,.47f,.17f));
        int bays = Mathf.RoundToInt(depth-.6f);
        float pitch = (depth-.6f)/bays;
        foreach(int side in new[]{-1,1})
            for(int i=0;i<bays;i++)
                KitAt(row,"Int_DivePanel",new(cx+side*(half-.063f),.03f,-.3f-(i+.5f)*pitch),
                    side>0?Face.Start:Face.End,new Vector3(pitch,1,1),finish);
        // Low beams, picture rails, wall lights and a pair of high-contrast backbar landmarks.
        for (float z=-1.2f; z>back; z-=3.7f)
        {
            Block("Crossbeam",0,3.04f,z,width,.16f,.19f,dark);
            foreach (int side in new[]{-1,1})
            {
                Block("Pilaster",side*(half-.07f),1.52f,z,.14f,3,.2f,dark);
                Block("Sconce",side*(half-.18f),2.15f,z,.11f,.42f,.18f,iron);
                KitAt(row,"Int_DiveLantern",new(cx+side*(half-.305f),1.99f,z),Face.Front,Vector3.one,finish);
            }
        }
        foreach (int side in new[]{-1,1})
        {
            Block("Rail",side*(half-.07f),1.07f,-depth/2,.14f,.09f,depth-.5f,oak);
            Block("Brass",side*(half-.13f),1.08f,-depth/2,.022f,.023f,depth-.5f,brass);
            float x = side * (half-.07f);
            bool poolSide = side > 0;
            string print = poolSide ? "Int_DiveLeague" : "Int_DiveFlyers";
            if (Kit(print) != null)
            {
                KitAt(row, print, new(cx+x-side*.025f,1.97f,-3.1f),
                    poolSide ? Face.Start : Face.End,Vector3.one,finish);
                // Keep the print dimmer than the neon and leave the centre for the illustration.
                var faded = new Color(.47f,.325f,.19f);
                Letter(poolSide ? "POOL LEAGUE" : "LAST CALL BLUES", x-side*.09f,2.38f,-3.1f,.76f,.145f,faded,side*90);
                Letter(poolSide ? "NO TRICK SHOTS" : "FRI   /   $5", x-side*.09f,1.62f,-3.1f,.76f,.127f,faded,side*90);
            }
            else
            {
                Block("Print",x,1.97f,-3.1f,.12f,1.2f,1.12f,ink);
                Letter(poolSide ? "POOL\nTUESDAYS" : "LIVE BLUES\nFRIDAYS",x-side*.08f,1.97f,-3.1f,.94f,1.07f,brass.color,side*90);
            }
        }
        float offset = (half + .84f)*.5f, span = Mathf.Min(2.4f,half-1.05f);
        Block("Neon backing",offset,2.46f,back+.05f,span,.74f,.095f,ink);
        Letter("<i>THE DIVE</i>",offset,2.46f,back+.12f,span-.13f,.55f,new Color(.1f,.63f,.37f));
        Block("Underline",offset,2.18f,back+.12f,span*.77f,.018f,.02f,mint);
        // Move the league board over the pool table, away from the bartender label.
        Block("Scoreboard",half-.055f,2.02f,mid,.105f,.98f,2.12f,finish("Walnut"));
        Block("Chalk",half-.12f,2.02f,mid,.04f,.87f,1.99f,ink);
        Letter("POOL LEAGUE\nHOME   7   /   5   AWAY",half-.155f,2.02f,mid,1.82f,.72f,new Color(.53f,.36f,.19f),90f);
        if (half > 3.52f)
            KitAt(row,"Int_DiveHarbor",new(cx+half-.85f,1.48f,back+.06f),Face.Front,Vector3.one,finish);
        // Copper service pipe with bracket collars along the brickwork.
        Block("Pipe",0,2.963f,back+.106f,width,.053f,.06f,finish("Copper"));
        foreach (int side in new[]{-1,1})
        {
            Block("Downpipe",side*(half-.23f),1.96f,back+.106f,.065f,2.05f,.06f,finish("Copper"));
            for(int k=0;k<4;k++)
                Block("Clamp",side*(half-.23f),1.24f+k*.53f,back+.106f,.092f,.05f,.1f,brass);
        }
        // A pair of shaded amber lamps bookend the counter.
        for (int side=-1; side<=1; side+=2)
        {
            float x = side * (Mathf.Min(width-1.6f,5.6f)*.5f-.21f);
            KitAt(row,"Int_DiveLantern",new(cx+x,1.115f,bar),Face.Front,Vector3.one*.82f,finish);
        }
        Block("Warm lip",0,.923f,bar+.435f,Mathf.Min(width-1.7f,5.45f),.009f,.012f,finish("Amber"));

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
        PointLight(row,"CounterLight",new(cx,2.12f,bar+.30f),new(1,.69f,.43f),3.2f,4.2f);
        PointLight(row,"Tap bounce",new(cx-1.32f,1.78f,bar+1.76f),new(1,.72f,.44f),1.55f,3.6f);
        PointLight(row,"Bottle glow",new(cx+offset,2.08f,back+.95f),new(.16f,1,.63f),2.4f,3.7f);
        PointLight(row,"Pool green",new(cx+half-1.36f,1.85f,mid),new(.48f,1,.82f),3.3f,4.4f);
        PointLight(row,"Jukebox rose",new(cx-half+1.7f,2.54f,mid),new(1,.23f,.38f),4.4f,4.7f);
        PointLight(row,"Dance floor",new(cx,2.56f,mid+.95f),new(.55f,.52f,1),5.8f,5.6f);
        PointLight(row,"RoomLight",new(cx,2.39f,-3),new(1,.58f,.32f),7,6.2f);
    }
}
