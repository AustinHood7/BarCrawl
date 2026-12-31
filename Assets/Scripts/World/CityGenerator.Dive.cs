using UnityEngine;

public partial class CityGenerator
{
    internal Material PintMaterial { get => _pint ? _pint : _pint = Mat(new Color(.86f,.39f,.075f),.78f,new Color(.19f,.055f,.008f)); private set => _pint = value; }
    Material _pint;

    void BuildDrinkShelf(Transform row, float x, float z)
    {
        var shelf = new GameObject("Drink shelf").AddComponent<DiveDrinkShelf>();
        shelf.transform.SetParent(row,false);
        shelf.transform.localPosition = new Vector3(x,2.21f,z);
        DrinkShelf = shelf;

        var walnut = Mat(new(.27f,.14f,.075f),.35f);
        var dark = Mat(new(.065f,.045f,.035f),.25f);
        var glass = Mat(new(.65f,.9f,1f),.84f,new(.34f,.63f,.76f));
        var cream = Mat(new(1f,.93f,.74f),.32f,new(.86f,.72f,.46f));
        var normal = Mat(new(.10f,.075f,.047f),.28f);
        var selected = Mat(new(.14f,.37f,.25f),.32f,new(.09f,.24f,.14f));
        var frame = shelf.transform;
        Box("Back bar",frame,new(0,-.68f,-.18f),new(4.19f,2.97f,.17f),dark,false);
        foreach (int side in new[]{-1,1})
            Box("Stile",frame,new(2.055f*side,-.60f,0),new(.10f,2.99f,.30f),walnut,false);
        Box("Cornice",frame,new(0,.89f,0),new(4.26f,.085f,.36f),walnut,false);
        Box("Cabinet",frame,new(0,-1.47f,0),new(4.0f,1.30f,.30f),walnut,false);
        for (int i=-2;i<=2;i++)
            Box("Cabinet panel",frame,new(.79f*i,-1.45f,.16f),new(.736f,1.10f,.03f),dark,false);
        Transform pedestal = null;
        for (int i = 0; i < Drinks.Shelf.Length; i++)
        {
            if (i == 0 || DiveDrinkShelf.Level(i) != DiveDrinkShelf.Level(i-1))
            {
                pedestal = new GameObject("Bottle rail").transform;
                pedestal.SetParent(frame,false);
                pedestal.localPosition = Vector3.up * DiveDrinkShelf.Level(i);
                Box("Ledge",pedestal,new(0,-.10f,0),new(4.02f,.06f,.34f),walnut,false);
                Box("Trim",pedestal,new(0,-.078f,.17f),new(4.0f,.012f,.015f),cream,false);
            }
            float offset = DiveDrinkShelf.Center(i);
            var info = Drinks.Get(Drinks.Shelf[i]);
            var tile = Box("Price plaque",pedestal,new(offset,-.20f,.13f),new(.645f,.145f,.035f),normal,false);
            _static.Remove(tile); // Highlight changes the renderer material.
            shelf.SetPlaque(i,tile.GetComponent<Renderer>(),normal,selected);
            var label = SignText(pedestal,$"{info.Label}  ${info.Price}",new(offset,-.20f,.152f),
                new(.59f,.113f),new(1f,.76f,.46f));
            if (label)
            {
                PriceLetters(label);
                label.color = new Color(1f,.82f,.57f);
            }
            BuildShelfGlass(pedestal, offset, Drinks.Shelf[i], glass, cream);
        }
    }

    // A price on the shelf: painted in the sign lettering, small enough for its board.
    static void PriceLetters(TMPro.TextMeshPro label)
    {
        label.font = UIKit.Font(UIKit.Face.Sign);
        label.fontSharedMaterial = label.font.material;
        label.fontStyle = TMPro.FontStyles.Normal;
        label.fontSizeMin = .4f;
    }

    // Exaggerated profiles for the view across the bar. Dimensions in metres from the ledge.
    void BuildShelfGlass(Transform shelf, float x, DrinkType drink, Material glass, Material cream)
    {
        Vector3 At(float dx, float y, float z = 0) => new(x+dx, y-.07f, .045f+z);
        void Band(float bottom, float top, float width, Material mat) =>
            Prim(PrimitiveType.Cylinder, drink.ToString(), shelf, At(0,(bottom+top)*.5f),
                new(width,(top-bottom)*.5f,width),mat,false);
        void Glint(float dx,float y,float z,float height) =>
            Box("Reflection",shelf,At(dx,y,z),new(.014f,height,.009f),glass,false);

        switch (drink)
        {
            case DrinkType.Lager:
            case DrinkType.IPA:
            case DrinkType.Stout:
                var gold = Mat(new(.95f,.47f,.05f),.68f,new(.58f,.18f,.012f));
                if (drink == DrinkType.Stout) gold = Mat(new(.19f,.06f,.03f),.62f,new(.07f,.015f,.006f));
                if (drink == DrinkType.IPA) gold = Mat(new(.87f,.27f,.03f),.62f,new(.48f,.06f,.005f));
                Band(0,.026f,.20f,glass);
                Band(.026f,.25f,.19f,gold);
                Glint(.055f,.134f,.078f,.16f);
                foreach (float y in new[]{.06f,.205f})
                    Box("Handle",shelf,At(-.128f,y),new(.095f,.027f,.034f),cream,false);
                Box("Grip",shelf,At(-.167f,.133f),new(.028f,.16f,.034f),cream,false);
                Band(.245f,.289f,.21f,cream);
                for (int i=-1;i<=1;i++)
                    Prim(PrimitiveType.Sphere,"Foam",shelf,At(i*.057f,.285f,.016f),
                        new(.102f,i == 0 ? .085f : .06f,.13f),cream,false);
                break;
            case DrinkType.Tequila:
                var fire = Mat(new(.94f,.15f,.035f),.68f,new(.68f,.045f,.008f));
                Band(0,.036f,.125f,glass);
                Band(.036f,.094f,.134f,fire);
                Band(.094f,.151f,.15f,fire);
                Band(.151f,.165f,.16f,cream);
                Glint(.035f,.12f,.067f,.045f);
                break;
            case DrinkType.Margarita:
            case DrinkType.EspressoMartini:
                var pink = Mat(new(.94f,.065f,.28f),.6f,new(.65f,.015f,.14f));
                if (drink == DrinkType.EspressoMartini) pink = Mat(new(.23f,.08f,.04f),.55f,new(.10f,.025f,.01f));
                var lime = Mat(new(.58f,.92f,.12f),.3f,new(.32f,.58f,.03f));
                Band(0,.015f,.16f,glass);
                Band(.015f,.133f,.028f,glass);
                for (int i=0;i<6;i++)
                    Band(.12f+.022f*i,.143f+.022f*i,.068f+.038f*i,pink);
                Band(.252f,.265f,.27f,glass);
                if (drink == DrinkType.EspressoMartini) { Band(.256f,.282f,.26f,cream); break; }
                Prim(PrimitiveType.Cylinder,"Lime wheel",shelf,At(-.11f,.274f,.027f),
                    new(.098f,.012f,.098f),lime,false,Quaternion.Euler(90,0,0));
                Prim(PrimitiveType.Cube,"Straw",shelf,At(.083f,.287f),new(.014f,.131f,.014f),
                    cream,false,Quaternion.Euler(0,0,-25));
                break;
            case DrinkType.EnergyDrink:
                var red = Mat(new(.86f,.03f,.08f),.6f,new(.45f,.01f,.02f));
                Band(0,.27f,.138f,red);
                Band(.26f,.278f,.13f,glass);
                for(int j=0;j<3;j++) Band(.05f+j*.06f,.073f+j*.06f,.145f,cream);
                break;
            case DrinkType.Water:
                var blue = Mat(new(.08f,.63f,.85f),.72f,new(.015f,.28f,.52f));
                Band(0,.02f,.158f,glass);
                Band(.02f,.225f,.155f,blue);
                Band(.083f,.159f,.16f,glass);
                Band(.225f,.253f,.12f,blue);
                Band(.253f,.315f,.07f,blue);
                Band(.315f,.344f,.087f,cream);
                break;
            default:
                var (hex,width,body) = drink switch
                {
                    DrinkType.Fireball => ("EF3816",.21f,.225f),
                    DrinkType.Whiskey => ("C96718",.21f,.225f),
                    DrinkType.Vodka => ("70B5F4",.13f,.265f),
                    DrinkType.Rum => ("9B3524",.19f,.212f),
                    DrinkType.Gin => ("27AC8E",.174f,.245f),
                    DrinkType.Champagne => ("426830",.14f,.20f),
                    DrinkType.Absinthe => ("82C51B",.165f,.21f),
                    _ => ("E37832",.175f,.285f)
                };
                ColorUtility.TryParseHtmlString("#"+hex,out Color tint);
                var bottle = Mat(tint,.72f,tint*.3f);
                Band(0,body,width,bottle);
                Glint(width*.31f,body*.74f,width*.39f,.066f);
                if (drink == DrinkType.LongIsland)
                {
                    Band(body,body+.012f,width+.01f,cream);
                    Prim(PrimitiveType.Cube,"Straw",shelf,At(.038f,.308f),new(.018f,.11f,.018f),
                        glass,false,Quaternion.Euler(0,0,-22));
                    break;
                }
                Band(body,body+.028f,width*.73f,bottle);
                Band(body+.026f,.337f,width*.4f,bottle);
                Band(.337f,.365f,width*.48f,cream);
                Band(.055f,body*.63f,width+.004f,drink == DrinkType.Vodka ? glass : cream);
                Band(.079f,.093f,width+.009f,bottle);
                break;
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
        Letter("OPEN  \u2022  21+",0,2.58f,.22f,.94f,.17f,new(.97f,.47f,.17f));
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
        float offset = (half + 2.11f)*.5f, span = Mathf.Clamp(half-2.3f,.6f,2.25f);
        if (half > 3f)
        {
            Block("Neon backing",offset,2.46f,back+.05f,span,.74f,.095f,ink);
            Letter("<i>THE DIVE</i>",offset,2.46f,back+.12f,span-.13f,.55f,new Color(.1f,.63f,.37f));
            Block("Underline",offset,2.18f,back+.12f,span*.77f,.018f,.02f,mint);
        }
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
            bool table = KitAt(row,"Int_PPoolTable",new(cx+pool,.03f,mid),Quaternion.identity,Vector3.one,finish) || Kit("Int_PPoolTable") != null;
            foreach (int side in new[]{-1,1}) PatronSpot(row,new(cx+pool,.03f,mid+side*1.72f),Vector3.back*side,200);
            if (table) ColliderBox(row,new(cx+pool,.45f,mid),new(1.34f,.9f,2.5f));
            else
            {
                Block("Billiards",pool,.73f,mid,1.32f,.23f,2.46f,dark,true);
                Block("Baize",pool,.852f,mid,1.17f,.03f,2.31f,felt);
            }
            Block("Pool lamp",pool,2.33f,mid,.61f,.24f,1.72f,felt);
            Block("Pool diffuser",pool,2.202f,mid,.54f,.027f,1.63f,mint);
            for(int i=-1;i<=1;i+=2) Block("Chain",pool,2.76f,mid+i*.55f,.018f,.84f,.018f,iron);

            float j = -half+.37f;
            if (Kit("Int_PJukebox") != null)
            {
                KitAt(row,"Int_PJukebox",new(cx+j,.03f,mid),Quaternion.Euler(0,90,0),Vector3.one*1.08f,finish);
                ColliderBox(row,new(cx+j,.85f,mid),new(.61f,1.65f,1.0f));
            }
            else Block("Jukebox",j,.85f,mid,.61f,1.65f,1.14f,dark,true);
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
        FillDive(row,cx,half,depth,bar,back,mid,Mathf.Clamp(width-1.6f,2f,5.6f),finish);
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
