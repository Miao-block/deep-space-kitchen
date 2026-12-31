#if COOKING_WALL
using ProbablyStolenCooking.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingUi
{
    internal static PixelWindow CreateDoughWindow(GameItem owner,CookingGameplay.DoughStation station)
    {
        var view=new DoughView(owner,station,null);
        var panels=view.Panels.ToList();
        if(station.Drive is { } drive)
        {
            panels.Add(view.PowerBay=MachineHelper.PowerPanel(drive.Battery).SetHidden(true));
            panels.Add(view.ModuleBay!);
        }
        // Only change the display order. Keep the original storage order for
        // inventory lookup. Expanding a tool drawer leaves the board in place.
        var window=MachineHelper.CreateMachineryWindow(true,
            panels.Count==5?new[]{1,0,2,3,4}:new[]{1,0,2},panels.ToArray());
        window.SetTitle(owner.name);
        BindDough(view,window);
        return window;
    }

    private static void BindDough(DoughView view,PixelWindow window)
    {
        Attach(window,view);
        window.openCallback+=view.Sync;
        window.closeCallback+=view.Suspend;
    }

    // Match the original opening clamp only when the player makes the page larger.
    // Closing, refreshing and manual placement must keep the chosen position.
    private static void FitExpandedBoard(PixelWindow window,int oldWidth,int oldHeight)
    {
        if(window.widthPixels<=oldWidth && window.heightPixels<=oldHeight)return;
        if(window.handler==null || RenderHandler.current?.windowUICanvas==null)return;
        var rect=window.rectTransform;
        if(rect!=null && rect.parent!=null)window.FixBounds();
    }

    private static PixelWindow CombinedBoard(GameItem board,BoardView cut)
    {
        bool white=false;
        PixelWindow window=null!;
        MachineryPanel[] chopping=null!;
        DoughView dough=null!;
        void SelectBoard(bool showDough)
        {
            if(white==showDough)return;
            if(white)dough.Suspend();
            white=showDough;
            cut.Working=!white;
            dough.Visible=white;
            // SetHidden validates the native row synchronously. If both boards
            // overlap for even one validation, the row stores the taller height
            // on the cutting panels and never shrinks them again.
            if(!white)dough.Panels[1].SetHidden(true);
            foreach(var p in chopping)p.SetHidden(white);
            if(white)dough.Panels[1].SetHidden(false);
            window.SetTitle(white?"备菜板 · 白案":"备菜板");
            if(white)dough.Sync();else cut.Refresh();
            window.Validate();
        }
        void Toggle()
        {
            if(ItemMouseDragHandler.current?.IsDraggingItem==true)return;
            int width=window.widthPixels,height=window.heightPixels;
            SelectBoard(!white);
            FitExpandedBoard(window,width,height);
        }
        var enter=new MachineryButton("切换白案",Toggle,84,17);
        enter.SetDescription("切换到白案。待切食材留在原位。");
        chopping=new[]{
            MachineHelper.Panel("切配",cut.Controls,"cooking_board_slot",false).SetMinWidth(164),
            MachineHelper.Panel("待切",cut.Input,"cooking_board_in",false),
            MachineHelper.Panel("已切好",Vertical(cut.Output,enter),"cooking_board_out",false)};
        dough=new DoughView(board,CookingGameplay.EnsureBoardDough(board),Toggle){Visible=false};
        foreach(var p in dough.Panels)p.SetHidden(true);
        // Do not attach any of the board's native storage nodes to a second window.
        window=MachineHelper.CreateMachineryWindow(true,new[]{1,0,2,4,3,5},chopping.Concat(dough.Panels).ToArray());
        window.SetTitle("备菜板");
        Attach(window,cut);
        BindDough(dough,window);
        window.closeCallback+=()=>{if(white)SelectBoard(false);};
        return window;
    }

    private sealed class DoughView : WindowView
    {
        internal readonly MachineryPanel[] Panels;
        internal readonly MachineryPanel? ModuleBay;
        internal MachineryPanel? PowerBay;
        private int page;
        internal bool Active=>Visible && station.WindowActive && Window.IsVisible() &&
            Window.rectTransform!=null && Window.rectTransform.gameObject.activeInHierarchy;

        // A deferred drop belongs to one item in one cell, one visit to this page
        // and one batch. Closing and reopening the same panel still cancels it.
        internal Action GuardDrop(GameItemElement item,RectTransform target,Vector2 point,Action commit)
        {
            var origin=item.parentInventory;
            var shape=item.modifiedShape;
            var cell=(shape.minX,shape.minY,shape.orientation,shape.flipped);
            int units=item.unitCount,visit=page;
            var batch=station.Batch;
            bool hand=batch.HandMode,used=false;
            return ()=>
            {
                if(used)return;
                used=true;
                if(visit!=page || !Active || !station.Ready || KitchenRelease.Blocked || DoughCapture.Busy ||
                    !ReferenceEquals(batch,station.Batch) ||
                    hand!=batch.HandMode || target==null || !target.gameObject.activeInHierarchy ||
                    !target.IsChildOf(Window.rectTransform) || !target.rect.Contains(target.InverseTransformPoint(point)) ||
                    item.IsDestroyed() || units<=0 || item.unitCount!=units || origin==null ||
                    !ReferenceEquals(origin,item.parentInventory) || !origin.childItems.Contains(item) ||
                    origin.IsRemoveLocked() || !item.MayRemove() || item.MaxNumRemove()<1 ||
                    ItemPinHelper.IsPinned(item) || !GeneralHelper.IsItemEffectivelyOwned(item))return;
                var now=item.modifiedShape;
                if(cell!=(now.minX,now.minY,now.orientation,now.flipped) ||
                    FrontAt(item,point) is not { } front || !front.IsChildOf(target))return;
                commit();
            };
        }
        internal Action? DropAt(GameItemElement item,Transform front,Vector2 point)
        {
            if(!Active || !pad.isActiveAndEnabled)return null;
            if(!front.IsChildOf(pad.transform))return null;
            var rect=(RectTransform)pad.transform;
            var p=rect.InverseTransformPoint(point);
            if(!pad.Map(p,out var uv,false))
            {
                if(!station.Batch.HandMode || !rect.rect.Contains(p))return null;
                return GuardDrop(item,rect,point,()=>
                {
                    if(pad.isActiveAndEnabled && !pad.Map(rect.InverseTransformPoint(point),out _,false))
                        Report("请放入碗内");
                });
            }
            pad.SnapVisibleEdge(ref uv);
            float x=uv.x,y=uv.y;
            var preview=pad.Preview;
            int count=wanted;
            return GuardDrop(item,rect,point,()=>
            {
                if(!pad.isActiveAndEnabled || !ReferenceEquals(preview,pad.Preview) || wanted!=count ||
                    !pad.Map(rect.InverseTransformPoint(point),out var here,false))return;
                pad.SnapVisibleEdge(ref here);
                if(here!=uv)return;
                var before=station.Batch;
                string id=item.identifier;
                int units=item.unitCount;
                string? skin=pad.Preview?.Shape;
                var result=station.Drop(item,x,y,skin,wanted);
                Debug.Log($"[DOUGH_DROP] target={(before.HandMode?"bowl":"sheet")} skin={skin??before.Shape} x={x:F3} y={y:F3} item={id} units={units} result={result}");
                if(!ReferenceEquals(station.Batch,before))
                {
                    ClearPreview();
                    RestoreChoice();
                    ResetTool();
                }
                Report(result);
            });
        }
        internal bool Visible=true;
        private readonly CookingGameplay.DoughStation station;
        internal CookingGameplay.DoughStation Station=>station;
        private readonly DoughPad pad;
        private readonly MachinerySlider batch;
        private readonly MachineryText feedback=Small(" ",DoughPad.Display,13,8),qty=Small(" ",38,13,8),dose=Small(" ",100,13,8);
        private readonly MachineryButton mode,method,film,make,finish,shape,apply,pick;
        private readonly MachineryButton? automatic;
        private readonly MachinerySlider liquid;
        private readonly MachineryStack materials,stock,shaping,forms,closure,devices;
        private bool showInput,showTools,showPower,manual;
        private GameItem? selected;
        private (DoughBatch Batch,GameItem? Item,string Shape,int Count,long Volume,long Extra,string Name)? shown;
        private readonly List<(MachineryButton Button,string Key)> handTools=new();
        private static readonly (string Key,string Name)[] plain={("round","圆皮"),("rect","方皮"),("strip","面条"),("ball","团子")};
        private static readonly (string Key,string Name)[] stuffed={("fold","对折"),("gather","收口"),("wrap","卷起")};
        private int wanted=1,actual=-1,index;
        private float expire;
        private string message="";
        private long oldVolume=-1;
        private bool oldCover;
        internal DoughView(GameItem item,CookingGameplay.DoughStation line,Action? back) : base(item)
        {
            station=line;
            var surface=Small(" ",DoughPad.Display,DoughPad.Display);
            var rect=(RectTransform)new GameObject("DoughSurface",typeof(RectTransform)).transform;
            rect.SetParent(surface.rectTransform,false);
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
            rect.anchoredPosition=Vector2.zero;
            rect.sizeDelta=new Vector2(DoughPad.Display,DoughPad.Display);
            var image=rect.gameObject.AddComponent<RawImage>();
            image.raycastTarget=true;
            pad=rect.gameObject.AddComponent<DoughPad>();
            pad.Bind(image,line,Report);

            MachineryButton Key(string name,int width,Action callback,string hint)
            {
                var btn=new MachineryButton(name,callback,width,16).SetFillWidth(false);
                btn.SetDescription(hint);
                return btn;
            }
            MachineryButton Device(string name,string key,string hint,int w=49)
            {
                var btn=Key(name,w,()=>Choose(key),hint);
                handTools.Add((btn,key));return btn;
            }
            liquid=LiquidSlider();
            make=Key("全部加入",100,()=>Act("mix"),"加入暂存的整批材料。");
            film=Key("覆膜",100,()=>Act("cover"),"工具格放保鲜膜。一卷十张，同盆揭下后可反复盖回，取空后换新。");
            materials=Stack(true,2,NativeSlot(line.Materials,88,88),dose,liquid,make);
            pick=Key("选馅",100,Cycle,"点暂存格选馅，再点取消。也可按此键轮换，包好才用掉。");
            stock=Stack(true,2,NativeSlot(line.Filling,88,88),pick);
            var inputs=Stack(true,2,materials,stock);
            var toolbar=Stack(false,2,Key("材料",38,()=>Toggle(0),"揉面时加材料，定型时选馅。"),
                mode=Key("定型",34,ChangeMode,"回揉保留原馅，需重新封口。多份请先取到剩一份。"),
                Key("取用",42,()=>Toggle(2),"取出面坯、覆膜或使用厨具。"))
                .SetMainAlign(MachineryStack.Align.Start);
            if(line.Drive!=null)
            {
                ModuleBay=MachineHelper.Panel("模组",line.Drive.Modules,"modules",true).SetHidden(true);
                toolbar.Add(Key("电源",36,()=>Toggle(3),"展开电池和模组。"));
            }
            if(back!=null)toolbar.Add(Key("切配",36,back,"返回同一张备菜板。"));
            method=Key("快捷",40,Switch,"切换快捷与手动包馅。暂存格物品保留。");
            toolbar.Add(method);
            batch=BatchSlider();
            shape=Key("圆皮",54,NextShape,"点击切换。对折每枚不足 180 mL 为饺子，否则为馅饼。大米粉超四成收口成汤圆，否则需醒发才能做包子。");
            apply=Key("制坯",58,Form,"按当前份数与形状定型，快捷模式会包入选中的馅。");
            forms=Stack(false,2,shape,apply);
            shaping=Stack(false,2,qty,batch,forms);
            closure=Stack(false,2,Device("对折","fold","从面皮边沿向另一侧折叠。",55),
                Device("收拢","gather","从四周往中间拢。",55),Device("卷起","wrap","从一端向另一端卷。",55),
                Device("捏合","seal","沿接缝划过封口。",55));
            // Presets and manual seams are mutually exclusive. Give them the
            // same line before the first validation, including on a saved sheet.
            closure.rectTransform.gameObject.SetActive(false);
            var phase=Stack(true,0,shaping,closure);
            phase.ResizePixels(DoughPad.Display,16);
            var workspace=Stack(true,2,toolbar,phase,feedback,surface)
                .SetMainAlign(MachineryStack.Align.Start);
            finish=Key("取出面坯",100,()=>Act("out"),"按所选份数收进出品格，同批合为一件。");
            devices=Stack(true,2,
                Stack(false,2,Device("擀面","roll","放入擀面杖后按住拖动。"),Device("切割","cut","放入厨刀，横贯单份无馅面坯。")),
                Stack(false,2,Device("翻面","flip","放入刮刀，从面边掀起。"),Device("烙印","heat","放入等离子切割机，划出局部焦斑。")));
            // The stock intake absorbs free height. A direct intake in a
            // variable stack retained its expanded height on the next page.
            var tools=Stack(true,2,NativeSlot(line.Tools,104,72),devices,film,finish,NativeSlot(line.Output,104,88));
            if(line.Auto)
            {
                automatic=Key("自动揉面",100,()=>Act("auto"),"自动揉面需电池，手工揉面不耗电。");
                tools.Add(automatic);
            }
            Panels=new[]{ MachineHelper.Panel("暂存",inputs,"dough_input",false).SetHidden(true),
                MachineHelper.Panel("白案",workspace,"dough_work",false),
                MachineHelper.Panel("工具与出品",tools,"dough_tools",false).SetHidden(true) };
        }

        private MachinerySlider LiquidSlider()
        {
            var liquid=new MachinerySlider(station.LiquidMl,100).SetFillWidth(false).SetWidth(100).SetRange(1,500,1);
            liquid.SetInt(station.LiquidMl,false);
            liquid.description="每瓶加入量。拖动调节，滚轮每次调 1 mL。";
            liquid.onChanged+=v=>{station.LiquidMl=Math.Clamp((int)Math.Round(v),1,500);Refresh();};
            BindWheelStep(liquid,()=>Active && station.Ready && station.MaterialsOpen &&
                station.Batch.HandMode && !station.Batch.Covered && !station.Batch.Table.Held);
            return liquid;
        }

        private MachinerySlider BatchSlider()
        {
            var slider=new MachinerySlider(1,70).SetFillWidth(false).SetWidth(70).SetRange(1,DoughBatch.MaxPieces,1);
            slider.description="拖动选择份数，滚轮每次调一份。取出时选择本批要取的份数。";
            slider.onChanged+=v=>
            {
                page++;
                wanted=Math.Clamp((int)Math.Round(v),1,DoughBatch.MaxPieces);
                if(!showTools && !station.HasFilling && selected==null)Preview();
                expire=0;Refresh();
            };
            BindWheelStep(slider,()=>Active && station.Ready && !station.Batch.HandMode &&
                !station.Batch.Covered && !station.Batch.Table.Held && actual==station.Batch.Count &&
                (showTools || !manual || !station.HasFilling) && slider.max==BatchLimit(station.Batch));
            return slider;
        }

        private (string Key,string Name)[] Options=>selected!=null||station.HasFilling?stuffed:plain;
        private void RestoreChoice()
        {
            selected=null;
            var b=station.Batch;
            string key=b.Filling>0?b.Closure:(pad.Preview??b).Shape;
            index=Math.Max(0,Array.FindIndex(Options,t=>t.Key==key));
        }
        private void ResetTool()=>pad.Tool=station.Batch.CanRollSheet?"wrap":
            station.ManualShape && station.HasFilling?stuffed[index%stuffed.Length].Key:"hand";
        private void ClearPreview()
        {
            shown=null;
            if(pad.Preview==null && pad.Result==null)return;
            pad.Preview=pad.Result=null;
            pad.Invalidate();
        }
        // A visual choice must never replace a saved sheet, flatten a filling or spend a portion.
        // Station.Drop repeats the preset inside the same transaction as the accepted ingredient.
        private void Preview()
        {
            var b=station.Batch;
            if(b.HandMode || b.Covered || !b.Formed || station.HasFilling || selected!=null)return;
            var copy=pad.Preview??Newtonsoft.Json.JsonConvert.DeserializeObject<DoughBatch>(Newtonsoft.Json.JsonConvert.SerializeObject(b));
            if(copy==null || !copy.Preset(plain[index%plain.Length].Key,wanted))return;
            pad.Preview=copy;
            pad.Tool="hand";
            pad.Invalidate();
        }
        private void NextShape()
        {
            if(!Active || station.Batch.HandMode || showTools || manual && station.HasFilling ||
                ItemMouseDragHandler.current?.IsDraggingItem==true)return;
            page++;
            if(SelectionVolume()<0){Refresh();return;}
            index=(index+1)%Options.Length;
            Preview();
            expire=0;
            Refresh();
        }
        internal bool CanPick(GameItem item)=>ReferenceEquals(item.parentInventory,station.Filling) &&
            Active && station.Ready && station.MaterialsOpen && !manual && !station.HasFilling &&
            !station.Batch.HandMode && !station.Batch.Covered && !station.Batch.Table.Held &&
            ItemMouseDragHandler.current?.IsDraggingItem!=true && station.CanSelect(item);

        internal Action GuardPick(GameItemElement item,Func<bool> stillHit)
        {
            int visit=page,units=item.unitCount;
            var batchAtPress=station.Batch;
            bool used=false;
            return ()=>
            {
                if(used)return;
                used=true;
                if(visit!=page || !ReferenceEquals(batchAtPress,station.Batch) || item.IsDestroyed() ||
                    item.unitCount!=units || !CanPick(item) || !stillHit() || station.FillingVolume(item)<=0)return;
                page++;
                expire=0;
                if(ReferenceEquals(selected,item))RestoreChoice();
                else
                {
                    if(selected==null)index=0;
                    selected=item;
                }
                Refresh();
            };
        }

        private RectTransform? outline;
        private Image? readyBar;
        private static Image Mark(RectTransform parent,Vector2 a,Vector2 b,Vector2 size,Color32 tint)
        {
            var t=(RectTransform)new GameObject("DoughMark",typeof(RectTransform)).transform;
            t.SetParent(parent,false);
            t.anchorMin=a;t.anchorMax=b;t.sizeDelta=size;t.anchoredPosition=Vector2.zero;
            var image=t.gameObject.AddComponent<Image>();
            image.raycastTarget=false;image.color=tint;
            return image;
        }
        private void Highlight(GameItem? item)
        {
            var target=(item as GameItemElement)?.background?.image?.rectTransform;
            if(target==null)
            {
                if(outline!=null && outline.gameObject.activeSelf)
                {
                    outline.gameObject.SetActive(false);
                    outline.SetParent(station.Filling.rectTransform,false);
                }
                return;
            }
            if(outline==null)
            {
                var mark=Mark(station.Filling.rectTransform,Vector2.zero,Vector2.one,Vector2.zero,Color.white);
                mark.type=Image.Type.Sliced;
                RenderHandler.current.SetHighlightColor(mark,RenderHandler.BackgroundColor.Green,RenderHandler.BackgroundType.Border);
                outline=mark.rectTransform;
            }
            if(outline.parent!=target)
            {
                outline.SetParent(target,false);
                outline.anchorMin=Vector2.zero;outline.anchorMax=Vector2.one;
                outline.anchoredPosition=Vector2.zero;outline.sizeDelta=Vector2.zero;
            }
            if(!outline.gameObject.activeSelf)outline.gameObject.SetActive(true);
        }

        private void Cycle()
        {
            if(!Active || !station.MaterialsOpen || manual || station.Batch.HandMode || station.HasFilling ||
                ItemMouseDragHandler.current?.IsDraggingItem==true)return;
            page++;
            expire=0;
            SelectionVolume();
            bool next=selected==null;
            var stockItems=station.Filling.childItems;
            foreach(var item in stockItems)
            {
                if(next && station.FillingVolume(item)>0)
                {
                    if(selected==null)index=0;
                    selected=item;
                    Refresh();return;
                }
                if(ReferenceEquals(item,selected))next=true;
            }
            RestoreChoice();Refresh();
        }
        private long SelectionVolume()
        {
            if(selected==null)return 0;
            long amount=selected is GameItemElement element && element.IsDestroyed()?-1:station.FillingVolume(selected);
            if(amount>0)return amount;
            RestoreChoice();
            expire=0;
            return -1;
        }
        private void Form()
        {
            if(!Active || showTools || station.Batch.HandMode || (manual && station.HasFilling))return;
            var before=station.Batch;
            long extra=SelectionVolume();
            var options=Options;
            string key=options[index%options.Length].Key;
            var preview=before.PreviewForm(key,wanted,extra);
            if(preview.Name=="" || shown!=(before,selected,key,wanted,before.Volume,extra,preview.Name))
            {Report("检查馅料和容量");return;}
            var result=station.Form(key,wanted,!manual,selected);
            if(!ReferenceEquals(before,station.Batch)){ClearPreview();RestoreChoice();ResetTool();}
            Report(result);
        }
        private void Switch()
        {
            if(!Active || station.Batch.HandMode || ItemMouseDragHandler.current?.IsDraggingItem==true)return;
            manual=!manual;station.ManualShape=manual;
            page++;
            RestoreChoice();expire=0;
            ResetTool();Refresh();
        }
        private void Expand()
        {
            station.MaterialsOpen=station.WindowActive&&showInput;
            station.ToolsOpen=station.WindowActive&&showTools;
            Panels[0].SetHidden(!station.MaterialsOpen);
            Panels[2].SetHidden(!station.ToolsOpen);
            ModuleBay?.SetHidden(!showPower);
            PowerBay?.SetHidden(!showPower);
        }
        private void Toggle(int panel)
        {
            if(!Active || ItemMouseDragHandler.current?.IsDraggingItem==true)return;
            page++;
            expire=0;
            showInput=panel==0&&!showInput;
            showTools=panel==2&&!showTools;
            showPower=panel==3&&!showPower;
            if(showTools){ClearPreview();RestoreChoice();}
            int width=Window.widthPixels,height=Window.heightPixels;
            Expand();Window.Validate();Refresh();
            if(showInput || showTools || showPower)FitExpandedBoard(Window,width,height);
        }
        internal void Sync()
        {
            if(Visible && !station.WindowActive)
            {
                page++;
                RestoreChoice();
            }
            station.WindowActive=Visible;
            if(Visible)
            {
                showTools=station.HasPortion || station.Filter!=null;
                showInput=!showTools && !station.Batch.HandMode;
                showPower=false;
                Expand();pad.Invalidate();Refresh();
            }
        }
        private void CancelOwnedDrag()
        {
            var drag=ItemMouseDragHandler.current;
            if(drag?.IsDraggingItem!=true || drag.GetCurrentItem() is not GameItemElement held)return;
            var source=held.parentInventory;
            var rect=Window.rectTransform;
            var point=(Vector2)KitchenInput.Position;
            bool InPanel(RectTransform target)=>target!=null && target.rect.Contains(target.InverseTransformPoint(point));
            bool over=rect!=null && FrontAt(held,point)?.IsChildOf(rect)==true;
            if(!Window.IsVisible() && !over)
            {
                // The native close callback may run after the window lost its raycast.
                over=pad!=null && InPanel((RectTransform)pad.transform) ||
                    station.MaterialsOpen && InPanel((station.Batch.HandMode?station.Materials:station.Filling).rectTransform);
            }
            if(over || ReferenceEquals(source,station.Filling) || ReferenceEquals(source,station.Materials) ||
                ReferenceEquals(source,station.Tools) || ReferenceEquals(source,station.Output))drag.Cancel();
        }
        internal void Suspend()
        {
            if(!station.WindowActive)return;
            page++;
            CancelOwnedDrag();
            station.WindowActive=station.ManualShape=manual=false;
            Highlight(null);
            selected=null;index=0;expire=0;pad.Tool="hand";
            station.MaterialsOpen=station.ToolsOpen=showInput=showTools=showPower=false;
            ClearPreview();
            pad.Stop();
            Expand();
        }
        private void ChangeMode()
        {
            if(!Active || !station.Ready || station.Batch.Covered || ItemMouseDragHandler.current?.IsDraggingItem==true)return;
            var b=station.Batch;
            bool shape=b.HandMode;
            bool fresh=!b.Shaped && b.Filling==0;
            if(shape ? !b.ShapeHand() : !b.ReturnHand()){Report(shape?CookingGameplay.DoughStation.NeedShape(b):"请先取到剩一份");return;}
            int width=Window.widthPixels,height=Window.heightPixels;
            page++;
            station.Changed();
            selected=null;index=0;
            pad.Tool="hand";
            showInput=shape;showTools=showPower=manual=station.ManualShape=false;
            ClearPreview();
            if(shape && fresh)Preview();
            else if(shape)RestoreChoice();
            Expand();Window.Validate();expire=0;pad.Invalidate();Refresh();
            if(shape)FitExpandedBoard(Window,width,height);
        }
        private void Choose(string key)
        {
            if(!Active || station.Batch.HandMode)return;
            ClearPreview();
            pad.Tool=key;
            Report(key switch{
                "cut"=>"用厨刀划过面坯","flip"=>"从边沿掀起面皮","roll"=>"按住拖动擀开",
                "seal"=>"沿合拢后的接缝划过","heat"=>"沿面皮表面划出烙印",
                "fold"=>"从边沿向另一侧折叠","gather"=>"从边缘向中心收拢",_=>"按住面皮从一端向另一端卷起"});
        }
        private void Act(string key)
        {
            if(!Active)return;
            if(!station.Ready){Report("请检查工作位置和设备状态");return;}
            var before=station.Batch;
            var result=station.Act(key,Math.Min(wanted,station.Batch.Count));
            if(!ReferenceEquals(before,station.Batch)){ClearPreview();RestoreChoice();}
            Report(result);
        }
        internal void Report(string msg)
        {
            message=msg;expire=Time.unscaledTime+2.5f;
            pad.Invalidate();Refresh();
        }
        // The shortcut illustration is separate from the sheet used for dropping food.
        // Build it only when the choice changes. No inventory item is touched here.
        private void ShowResult(string key,long extra,string name)
        {
            var b=station.Batch;
            var choice=(b,selected,key,wanted,b.Volume,extra,name);
            if(shown==choice)return;
            DoughBatch? result=null;
            // A staged choice can preview its result. A direct drop must show
            // the real, open skin until the player actually wraps it.
            if(name!="" && !manual && b.Filling==0 && extra>0)
            {
                // Changing just the number of pieces does not need a new JSON snapshot.
                var copy=shown is { } old && old.Batch==b && old.Item==selected && old.Shape==key &&
                    old.Volume==b.Volume && old.Extra==extra?pad.Result:null;
                copy??=Newtonsoft.Json.JsonConvert.DeserializeObject<DoughBatch>(Newtonsoft.Json.JsonConvert.SerializeObject(b));
                if(copy!=null && (copy.Filling>0 || copy.Add(new DrinkInput{Name=selected!.name},"filling",extra)) &&
                    copy.Form(key,wanted,true))result=copy;
            }
            shown=choice;
            pad.Result=result;
            pad.Invalidate();
        }
        private static string SizeText(string closure,long total,int count,decimal ml)
        {
            if(closure=="fold" && total<DoughBatch.PieMicroliters*count &&
                decimal.Round(ml,2,MidpointRounding.AwayFromZero)>=DoughBatch.PieMicroliters/1000m)
                return "不足 180 mL／枚";
            return $"{ml:0.##} mL／枚";
        }
        private static string HandGuide(DoughBatch b)
        {
            if(!b.Formed)return CookingGameplay.DoughStation.NeedShape(b);
            string rise=b.Fermentation>110?"发过头 · 塌泡":b.Fermentation>25?"已发起":
                b.Fermentation>0?"发酵中":"未发酵";
            string rest=b.RestSeconds>=DoughBatch.RestDuration?"醒透":b.Covered?"醒面中":"已成团";
            return rest+" · "+rise+(b.Covered?"":" · 可定型");
        }

        private int BatchLimit(DoughBatch b)=>showTools || manual && b.Filling>0
            ? Math.Max(1,b.Count) : Math.Max(1,b.MaxCount);

        internal override void Refresh()
        {
            if(!Visible)return;
            var b=station.Batch;
            if(oldVolume!=b.Volume || oldCover!=b.Covered)
            {oldVolume=b.Volume;oldCover=b.Covered;pad.Invalidate();}
            if(actual!=b.Count){actual=b.Count;wanted=Math.Max(1,actual);}
            int max=BatchLimit(b);
            wanted=Math.Clamp(wanted,1,max);
            if(batch.max!=Math.Max(2,max))batch.SetRange(1,Math.Max(2,max),1);
            if(batch.GetInt()!=wanted)batch.SetInt(wanted,false);
            if(batch.isDisabled!=(max<=1))batch.SetDisabled(max<=1);
            bool ready=station.Ready;
            bool locked=!ready||b.Covered;
            bool hand=b.HandMode;
            // A fresh stroke supersedes the previous drop or cancellation.
            if(pad.Acting)expire=0;
            if(hand || station.HasFilling)selected=null;
            long extra=SelectionVolume();
            if(hand){manual=false;pad.Tool="hand";ClearPreview();}
            station.ManualShape=station.WindowActive&&!hand&&manual;
            bool oilReady=b.CanRollSheet && selected==null;
            bool joining=manual&&station.HasFilling || oilReady;
            if(oilReady && pad.Tool=="hand")pad.Tool="wrap";
            bool changed=false;
            void Show(PixelElement node,bool on)
            {
                var g=node.rectTransform.gameObject;
                if(g.activeSelf==on)return;
                g.SetActive(on);changed=true;
            }
            Show(materials,hand);
            Show(make,hand);
            Show(stock,!hand);
            Show(pick,!hand&&!manual&&!station.HasFilling);
            Show(method,!hand);
            Show(shaping,!hand&&(showTools?b.Count>1:!joining));
            Show(forms,!joining&&!showTools);
            Show(closure,joining&&!showTools);
            Show(devices,!hand);
            Show(film,hand||b.Covered);
            Show(finish,!b.IsEmpty);
            string? blocked=!ready?"检查工作位置和设备状态":b.Covered?"先揭膜":null;
            if(liquid.isDisabled!=locked)liquid.SetDisabled(locked);
            Command(make,blocked??(station.Materials.childItems.Count==0?"暂存格为空":null),
                "将暂存区整批加入。单份粉和水瓶可直接拖到中央。");
            Command(film,!ready?"请检查设备状态":b.IsEmpty?"盆里没有面团":
                !b.Covered && !b.HasSheet && !station.HasTool("film")?"先将保鲜膜放入工具格。":null,
                b.Covered?"揭下的膜可在本盆重复使用。":b.HasSheet?"盖回原来的膜，不消耗新膜。":"一卷十张。盖膜后可醒面。");
            Command(finish,blocked??(b.IsEmpty?"盆里没有面团":wanted>b.Count?"先调整份数":null),"按所选份数收进出品格，同批合为一件。");
            Command(mode,blocked??(hand&&!b.Formed?CookingGameplay.DoughStation.NeedShape(b):
                !hand && b.Count!=1?"请先取到剩一份":b.IsEmpty?"盆里没有面团":null),
                hand?"定型后可选面皮、放馅。":"回揉保留原馅，需重新封口。");
            Command(method,blocked,manual?"切换到快捷包馅。暂存格物品保留。":"切换到手动包馅。暂存格物品保留。");
            if(automatic!=null)
            {
                string? reason=blocked??(b.Flour<=0 || b.Water<=0 || b.Filling>0?"先加粉和水，包馅前揉面。":station.Drive?.Problem());
                Command(automatic,reason,"自动揉面需电池。基础目标 65，品质模组可提高到 90。");
            }
            apply.SetDisabled(locked);
            shape.SetDisabled(locked);
            pick.SetDisabled(locked||station.Filling.childItems.Count==0);
            void Label(MachineryButton button,string caption){if(button.text!=caption)button.SetText(caption);}
            Label(finish,$"取出 {wanted}/{b.Count} 份");
            Label(film,b.Covered?"揭膜":"覆膜");
            Label(mode,hand?"定型":"回揉");
            Label(method,manual?"手动":"快捷");
            Label(pick,selected==null?"选馅":Compact(selected.name,10));
            Highlight(station.MaterialsOpen && !locked && !manual ? selected : null);
            bool canShape=hand && b.Formed && !locked;
            if(canShape && readyBar==null)
                readyBar=Mark(mode.rectTransform,Vector2.zero,new Vector2(1,0),new Vector2(-4,2),
                    new Color32(133,177,112,255));
            if(readyBar!=null)readyBar.enabled=canShape;
            var options=Options;
            Label(shape,options[index%options.Length].Name);
            Label(apply,options==stuffed?"包好":"制坯");
            foreach(var pair in handTools)
            {
                bool absent=pair.Key is "cut" or "roll" or "flip" or "heat" && !station.HasTool(pair.Key);
                pair.Button.SetDisabled(absent || locked || (oilReady && pair.Key is "fold" or "gather" or "seal"));
                if(absent && pair.Key==pad.Tool)ResetTool();
            }
            UpdateText(dose,$"每瓶 {station.LiquidMl} mL");
            UpdateText(qty,$"{wanted} 份");
            string guide="";
            if(hand || b.IsEmpty || showTools || joining)
            {
                shown=null;
                if(pad.Result!=null){pad.Result=null;pad.Invalidate();}
            }
            if(!b.IsEmpty && !hand)
            {
                if(showTools||joining)
                {
                    string size=SizeText(b.Closure,b.Volume,b.Count,b.Volume/1000m/b.Count);
                    guide=$"{b.Name}×{b.Count} {size}";
                    if(b.Filling>0)guide=$"{b.Name} · "+DoughPad.SealText(b);
                }
                else
                {
                    var key=options[index%options.Length].Key;
                    var preview=b.PreviewForm(key,wanted,extra);
                    ShowResult(key,extra,preview.Name);
                    guide=preview.Name==""?"检查馅料和容量":
                        $"预览 {preview.Name} ×{wanted} · {SizeText(key,b.Volume+extra,wanted,preview.Milliliters)}";
                    apply.SetDisabled(locked||preview.Name=="");
                }
            }
            if(!hand && b.SheetOil>0 && selected==null)
                guide=b.CanRollSheet?$"皮面油 {b.SheetOil/1000m:0.##} mL · 划过面皮卷起":
                    b.Shape=="roll"?"层酥卷 · 选擀面压平":$"{b.Name} · 层间油 {b.SheetOil/1000m:0.##} mL";
            else if(hand&&!b.IsEmpty)
                guide=pad.Acting?"":HandGuide(b);
            UpdateText(feedback,Compact(station.HasPortion?"捞出的食材在取用格，可直接把碗拖到锅上":
                station.Filter!=null?"取用格可卸下滤布、取滤渣":station.WasteBlocked?"请先处理或退回碗内废料":!ready?"检查工作位置和设备状态":
                Time.unscaledTime<expire?message:guide,DoughPad.Display/8));
            if(changed&&station.WindowActive)Window.Validate();
        }
    }
}
#endif
