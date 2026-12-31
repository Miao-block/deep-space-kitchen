#if COOKING_WALL


using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class WallPreview
{
    private static RectTransform? canvas, root, inventory;
    private static TMP_FontAsset? font;
    private static bool dirty, failed;
    private static Vector2 size;
    private static bool Dragging => ItemMouseDragHandler.current?.IsDraggingItem == true;
    private static bool InKitchen => wall.Current == Facing.Kitchen;
    private static float scale;
    private static int invIndex = -1;
    private static readonly Vector3[] corners = new Vector3[4];

    private static Transform? windowRoot;
    private static float probeAt;
    private static void RememberStore()
    {
        probeAt=Time.unscaledTime+2;
    }

    private static RectTransform? Viewport(RectTransform inv) =>
        inv.GetComponentInParent<Canvas>()?.rootCanvas.transform as RectTransform;

    private static bool AtShop()
    {
        var shop = EmporiumEntry.Instance;
        if (!ready || shop == null || !PlayerStore.HasInstance || !ReferenceEquals(owner, PlayerStore.Instance)
            || !IsKitchenUnlocked(owner)
            || shop.invWindow?.rectTransform == null || !shop.invWindow.rectTransform.gameObject.activeInHierarchy)
            return false;
        var inv = shop.invWindow.rectTransform;
        var view = Viewport(inv);
        if (view == null || view.rect.width<=0 || view.rect.height<=0) return false;
        if (probeAt>0 && Time.unscaledTime>=probeAt)
        {
            Debug.Log($"[CookingWall] view={view.rect} parent={(inv.parent as RectTransform)?.rect} location={owner!.playerLocation} physical={shop.storePhysical?.activeInHierarchy} counter={shop.backInvWindow?.rectTransform?.gameObject.activeInHierarchy} root={root!=null}");
            probeAt=0;
        }
        if (owner!.playerLocation != PlayerStore.PlayerLocation.IN_STORE) return false;
        if (shop.storePhysical==null || !shop.storePhysical.activeInHierarchy) return false;
        if (movingParts.Count!=0) return true;
        var counterWindow = shop.backInvWindow?.rectTransform;
        if (counterWindow == null || !counterWindow.gameObject.activeInHierarchy) return false;
        counterWindow.GetWorldCorners(corners);
        return view.rect.Contains(view.InverseTransformPoint((corners[0]+corners[2])*.5f));
    }

    internal static void Close(bool reloading=false)
    {
        ready = false;
        awaitingInventory = false;
        recovery = null;
        extracting = true;
        Leave();
        UnloadMarket();
        CookingAudio.Shutdown();
        ResetCameraSession();
        DisconnectKitchenPhones(reloading);
        purchasedCore=deliveringCore=jacksonOffer=null;
        if (pickup?.Window.rectTransform != null) pickup.Window.Destroy();
        pickup=null;
        DestroyWaste();
        if (bench?.Window.rectTransform != null) bench.Window.Destroy();
        if (rack?.Window.rectTransform != null) rack.Window.Destroy();
        if (hoodRail?.Window.rectTransform != null) hoodRail.Window.Destroy();
        if (fridge?.Window.rectTransform != null) fridge.Window.Destroy();
        if (pass?.Window.rectTransform != null) pass.Window.Destroy();
        bench = rack = hoodRail = fridge = pass = null;
        for(int i=0;i<2;i++)
        {
            if (mounts[i]?.Window.rectTransform != null) mounts[i]!.Window.Destroy();
            mounts[i] = null;
        }
        owner = null;
        CookingGameplay.Oven.Release();
        CookingGameplay.GrillMachine.ForgetAll();
        inventory = canvas = null;
    }

    private static void Leave()
    {
        CloseCameraSpeech();
        ClearView();
        wall.TryTurn(Facing.Counter, true, false, false);
    }

    private static void ClearView()
    {
        CloseMarket();
        HideMarketShelves();
        ovenPanel=null;
        ovenDrawing=null;
        CloseSheet();
        ResetWaste();
        ClearCookingVfx();
        ClearExtractor();
        CookingAudio.StopLoops();
        ReleaseIsolation();
        CancelTurn();
        ReleaseArrow();
        ReleaseHobs();
        DropZones.Clear();
        stations[0]=stations[1]=null;
        orderBannerObj=null;
        orderBannerHeader=orderBannerBody=null;

        openTools.Clear();
        ReleaseCounter();
        if (fridge?.Window.rectTransform != null && fridge.Window.IsVisible()) fridge.Window.Hide();
        if (bench?.Window.rectTransform != null && bench.Window.IsVisible()) bench.Window.Hide();
        if (rack?.Window.rectTransform != null && rack.Window.IsVisible()) rack.Window.Hide();
        if (hoodRail?.Window.rectTransform != null && hoodRail.Window.IsVisible()) hoodRail.Window.Hide();
        if (pickup?.Window.rectTransform != null && pickup.Window.IsVisible()) pickup.Window.Hide();
        if (inventory != null && invIndex >= 0) inventory.SetSiblingIndex(invIndex);
        invIndex = -1;
        if (root != null)
        {
            root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(root.gameObject);
        }
        root = null;
    }

    private static void Fail(Exception error)
    {
        failed = true;
        Debug.LogError("[CookingWall] " + error);
        Leave();
    }

    internal static void Tick()
    {
        if (!ready || failed) return;
        try
        {
            if (!AtShop()) { if (root != null || InKitchen) Leave(); return; }
#if COOKING_DINER
            CookingGameplay.TickCourses(Time.frameCount,Time.deltaTime,Time.timeScale>0&&Application.isFocused,
                GameOptionUIManager.Instance?.IsOpen==true,ChemicalHelper.IsNightSimulationRunning);
#endif
            var inv = EmporiumEntry.Instance.invWindow.rectTransform;
            var host = Viewport(inv);
            if (host == null || inv.parent == null) return;
            if (inventory != inv || host != canvas || windowRoot != inv.parent)
            {
                Leave();
                inventory = inv;
                windowRoot = inv.parent;
                canvas = host;
                font = host.GetComponentInChildren<TMP_Text>(true)?.font;
            }
            if (InKitchen && pickup != null && pickup.Window.IsVisible() && !AwaitingPickup &&
                !Dragging && movingParts.Count == 0) dirty=true;
            if (root == null || dirty || size != host.rect.size) Rebuild();
            MarketTick();
            if (MarketActive) return;
            AdvanceTurn();
            IsolateCounter();
            UpdateArrow();
            ReadStations();
            if(InKitchen && movingParts.Count==0 && ovenDrawing!=null)
            {
                RefreshOvenControls();
                ovenDrawing.Tick();
            }
            if (movingParts.Count==0) UpdateVentilation();
            UpdateCookingVfxAndAudio();
            UpdateTimer();
            WatchCameraPots();
            UpdateCameraSpeech();
        }
        catch (Exception error) { Fail(error); }
    }

    private static void Turn()
    {
        if (TurnBlocked()) return;
        turnKeyFrame = Time.frameCount;
        try
        {
            if (InKitchen)
            {
                CloseSheet();
                CloseWasteWindow();
                StartTurn(true);
            }
            else if (wall.TryTurn(Facing.Kitchen,true,false,false))
            {
                Rebuild();
                StartTurn(false);
            }
            IsolateCounter();
        }
        catch (Exception error) { Fail(error); }
    }

    // Coordinates are in the artwork's original 1920 x 1080 pixel space.
    private static RectTransform Box(string id, Transform parent, int x, int y, int w, int h)
    {
        var t = (RectTransform)new GameObject(id, typeof(RectTransform)).transform;
        t.SetParent(parent, false);
        t.anchorMin = t.anchorMax = t.pivot = new Vector2(0,1);
        t.anchoredPosition = new Vector2(x,-y);
        t.sizeDelta = new Vector2(w,h);
        return t;
    }

    private static Image Art(string id, int x, int y, int w, int h, Action? click = null)
    {
        var t = Box(id, root!, x,y,w,h);
        var image = t.gameObject.AddComponent<Image>();
        if (!id.StartsWith("_")) image.sprite = CookingArt.Sprite(id);
        if (image.sprite == null) image.color = Color.clear;
        image.raycastTarget = click != null;
        if (click != null)
        {
            var button = t.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var view=root;
            button.onClick.AddListener(() =>
            {
                // Check again on release. A stored click can outlive the wall
                // or a window can open over a transparent hole in its frame.
                if (view==null || view!=root || !FixtureClickAllowed()) return;
                click();
            });
        }
        return image;
    }

    private static bool FixtureClickAllowed() =>
        ready && root!=null && movingParts.Count==0 && Application.isFocused &&
        !Dragging && ItemMultiSelectHandler.current?.IsGroupDragging!=true &&
        !DoughCapture.Busy && !KitchenInput.Covered && !FridgeObscured();

    private static Image Art(string id, WallRect r, Action? click = null) =>
        Art(id,r.X,r.Y,r.W,r.H,click);

    private static Sprite? benchPanel, coolerPanel;
    private static void BuildRoomArt()
    {
        // Keep the lower storage and both stoves on the original background.
        // All three Images use "room" so the turn projects each cropped quad.
        var room = Art("room",0,0,1920,1080).sprite;
        if (room == null) throw new InvalidOperationException("room sprite missing");
        const int benchWidth = RoomGeometry.BenchPanelWidth;
        const int coolerWidth = RoomGeometry.CoolerPanelWidth;
        const int height = RoomGeometry.PanelHeight;
        void Panel(ref Sprite? crop, int sourceX, int targetX, int width)
        {
            if (crop == null || crop.texture != room.texture)
            {
                if (crop != null) UnityEngine.Object.Destroy(crop);
                var r = room.textureRect;
                var region = new Rect(r.x+r.width*sourceX/1920f,r.yMax-r.height*height/1080f,
                    r.width*width/1920f,r.height*height/1080f);
                crop = Sprite.Create(room.texture,region,new Vector2(.5f,.5f),
                    room.pixelsPerUnit,0,SpriteMeshType.FullRect);
            }
            Art("room",targetX,0,width,height).sprite = crop;
        }
        Panel(ref coolerPanel,benchWidth,0,coolerWidth);
        Panel(ref benchPanel,0,coolerWidth,benchWidth);
    }

    private static TMP_Text Label(string text, int x, int y, int w, int h, int pixels = 24)
    {
        var txt = Box("label",root!,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) txt.font = font;
        txt.fontSize = pixels;
        txt.alignment = TextAlignmentOptions.Center;
        txt.color = new Color32(255,232,162,255);
        txt.raycastTarget = false;
        txt.text = text;
        return txt;
    }

    private static void Rebuild()
    {
        ClearView();
        dirty = false;
        size = canvas!.rect.size;
        scale = Mathf.Min(size.x/1920f,size.y/1080f);
        root = Box("CookingRoom",windowRoot!,0,0,1920,1080);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(.5f,.5f);
        root.position=canvas.TransformPoint(canvas.rect.center);
        root.localScale = new Vector3(scale,scale,1);
        root.gameObject.AddComponent<KitchenPointerEvents>();
        if (!InKitchen)
        {
            ShareCounter();
            Arrow(false);
            if (wall.Has(Fixture.Camera))
            {
                // Place counter camera in the clear upper wall gap right of the shutter (x=1308..1424)
                // so it never overlaps the top-right Black Market PC monitor (x>=1580).
                var camBox = Box("camera", root!, 1308, 6, 116, 116);
                var camLens = Box("lens", camBox, 0, 0, 116, 116);
                camLens.anchorMin = Vector2.zero;
                camLens.anchorMax = Vector2.one;
                camLens.pivot = new Vector2(.5f, .5f);
                camLens.offsetMin = camLens.offsetMax = Vector2.zero;
                camLens.localScale = new Vector3(-1, 1, 1);
                var camImg = camLens.gameObject.AddComponent<Image>();
                camImg.sprite = CookingArt.Sprite("camera");
                if (camImg.sprite == null) camImg.color = Color.clear;
                camImg.raycastTarget = true;
                var button = camImg.gameObject.AddComponent<Button>();
                button.targetGraphic = camImg;
                button.onClick.AddListener(() => { if (!Dragging) SpeakCamera(Comment()); });
            }
            return;
        }
        invIndex = inventory!.GetSiblingIndex();
        inventory.SetAsLastSibling();
        var cover = Art("_cover",-1920,-1080,5760,3240);
        cover.color = new Color32(23,20,27,255);
        cover.raycastTarget = true;
        BuildRoomArt();
        Arrow(true);
        var zones = RoomGeometry.Zones(wall.Has(Fixture.Worktop));
        if (!wall.Has(Fixture.Worktop)) Art("damage",RoomGeometry.Damage);
        if (!wall.Has(Fixture.Shelf)) Art("machine",RoomGeometry.Machine);
        else
        {
            var shelf=Art("_spiceNiche",RoomGeometry.ShelfFrame);
            var holder=rack!.Window.rectTransform.gameObject;
            shelf.sprite=(holder.GetComponent<ShelfLining>() ?? holder.AddComponent<ShelfLining>()).SpriteForRack();
            shelf.color=Color.white;
            shelf.raycastTarget=false;
        }
        if (wall.Has(Fixture.Camera))
        {
            Art("camera",zones["camera"],()=>SpeakCamera(Comment()));
        }
        else if (CameraWaiting(owner!))
        {
            var camera = Art("camera",zones["camera"],InstallGift);
            camera.color = new Color32(200,190,152,190);
            const string apprentice = "厨师协会赠品 · 点按免费安装\n离线学徒机跟你学做菜，提醒火候，不向协会交报告。";
            camera.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText=apprentice;
        }
        BuildExtractor();
        if (!wall.Has(Fixture.Hood))
        {
            var vent=Art("_ventSwitch",1352,0,568,216,ToggleFan);
            vent.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText =
                "旧排风扇 · 点击开关\n铭牌上的保修期比这间当铺的租约早了十七年。";
        }
        else
        {
            var fanBtn = Art("_fan",1352,16,336,192,ToggleFan);
            fanBtn.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText =
                "抽油烟机 · 点按开关风机\n下方两排挂架可放厨具和调料。";
            BuildDigits();
            Art("_timer",1688,16,228,192,ToggleTimer).gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText =
                "灶台加热时间　分:秒\n关火保留，再点火归零。\n点按另设倒计时，每次加 30 秒，超过 5 分钟清零。";
        }
        if (wall.Has(Fixture.SecondStove)) Art("second",1636,224,280,480);
        else
        {
            var empty=Art("_coreSocket",1636,294,280,410);
            empty.raycastTarget=true;
            DropZones[empty.gameObject]=(1,Target.SecondCore);
            empty.gameObject.AddComponent<CoreHintOnHover>();
            empty.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText=SecondCoreHint();
            if (AwaitingPickup)
            {
                Label("柜台已满　灶芯暂存",1636,756,280,48,22);
                ShowGrid(pickup!,RoomGeometry.CorePickup);
                Label(wall.Has(Fixture.Hood) ? "拖到上方灶位安装" : "改造排风后可安装",1636,968,280,48,21);
            }
        }
        // The second-hob backplate is painted first, so it cannot cover the right half of the rail.
        if (wall.Has(Fixture.Hood)) Art("rail_c",RoomGeometry.RailFrame);
        if (wall.Has(Fixture.Fridge))
        {
            Art("fridge",RoomGeometry.Fridge);
            var door=Art("_coldDoor",RoomGeometry.FridgeDoor,ToggleFridge);
            door.gameObject.AddComponent<CustomUITooltipTrigger>().tooltipText="冰箱 · 点按开关门";
        }
        BuildOvenArt();
        BuildWaste();

        ShowGrid(bench!,zones["worktop"]);
        FitRecess(bench!,zones["worktop"]);
        if (wall.Has(Fixture.Shelf))
        {
            ShowGrid(rack!,zones["shelf"]);
            FitRecess(rack!,zones["shelf"]);
        }
        if (wall.Has(Fixture.Hood) && hoodRail != null)
        {
            ShowGrid(hoodRail,zones["hood_rail"]);
            FitRecess(hoodRail,zones["hood_rail"]);
        }
        ShareCounter();
        BuildStations();
        BuildVentilation();
        BuildCookingVfx();
        RevealOpenContainers();
        BuildMarketShelves();
        UpdateTimer();
    }

    private static void ShowGrid(Bay bay, WallRect zone)
    {
        bay.Window.Show();
        var t = bay.Window.rectTransform;
        t.SetAsLastSibling();
        // PixelWindow and its render nodes have zero-size rects. The child grid
        // starts at a top-left pivot after native padding, in canvas units.
        var grid = bay.Grid;
        var center = grid.rectTransform.TransformPoint(grid.widthPixels*.5f,-grid.heightPixels*.5f,0);
        float centerY = zone.Y + zone.H*.5f;
        t.position += root!.TransformPoint(zone.X+zone.W*.5f-960,540-centerY,0) - center;
    }

    private static TMP_Text? timerLabel;
    private static void ToggleTimer()
    {
        if (!KitchenPower) return;
        clock.Adjust(Time.time);

        UpdateTimer();
    }
    private static void UpdateTimer()
    {
        if (!InKitchen || !wall.Has(Fixture.Hood)) return;
        clock.Advance(Time.time);
        if (ShowDigits()) return;
        if (timerLabel == null || timerLabel.transform.parent != root)
        {
            // The dark LCD occupies [360,528) × [60,132) on the hood sprite.
            timerLabel = Label("",1713,76,166,72,25);
            timerLabel.enableAutoSizing = true;
            timerLabel.fontSizeMin = 14;
            timerLabel.fontSizeMax = 25;
            timerLabel.enableWordWrapping = false;
        }
        var text = KitchenPower ? clock.Display(wall.CanHeat(1)) : "";
        if (timerLabel.text != text) timerLabel.text = text;
    }
}
#endif









