#if COOKING_WALL
using HarmonyLib;
using Newtonsoft.Json;
using ProbablyStolenCooking.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingGameplay
{
    private const string RecipeKey=ModEntry.Id+".notebook.v1.";
    private static IEnumerable<string> SpiceNames=>Seasonings.Values.Select(x=>x.Name);
    internal static bool NotebookEnabled => true;
    internal static int AvailableRecipes(Dictionary<string,string> data)
    {
        if(!PlayerStore.HasInstance||!ReferenceEquals(PlayerStore.Instance.ModData(),data))return 3;
        int day=Math.Max(1,StoreStation.GetDayCounter());
        return ChefStanding.MenuSlots(WallPreview.OpeningReputation(PlayerStore.Instance,day));
    }

    internal static RecipeMemory? ReadRecipe(Dictionary<string,string> data,int row,out bool damaged)
    {
        damaged=false;
        if (row<0 || row>=RecipeMemory.Limit || !data.TryGetValue(RecipeKey+row,out var raw)) return null;
        try
        {
            var card=JsonConvert.DeserializeObject<RecipeMemory>(raw);
            if (card?.Valid()==true)
            {
#if COOKING_DINER
                FilterMenuAudience(card);
#endif
                return card;
            }
        }
        catch (JsonException) { }
        damaged=true;
        return null;
    }

    // Updates compare the previous revision. A stale edit cannot replace a
    // different card, and a damaged line is never auto-saved as an empty slot.
    internal static bool SaveRecipe(Dictionary<string,string> data,int row,long expected,RecipeMemory? card)
    {
        if (row<0 || row>=AvailableRecipes(data)) return false;
        var previous=ReadRecipe(data,row,out bool damaged);
        if (damaged || (previous?.Revision??0)!=expected) return false;
        string key=RecipeKey+row;
        if (card==null) return data.Remove(key);
        long revision=expected;
        if (data.TryGetValue(key+".last",out var value) &&
            (!long.TryParse(value,out revision) || revision<expected)) return false;
        if (revision==long.MaxValue) return false;
        card.Revision=revision+1;
        if (!card.Valid()) return false;
        data[key]=JsonConvert.SerializeObject(card);
        data[key+".last"]=card.Revision.ToString();
        return true;
    }

    static partial void MatchRecipe(RecipeMemory card,FinishedPortion dish);

    internal static Action RecipeDrop(GameItemElement item,Func<bool> active,Action<RecipeMemory?> copy)
    {
        var origin=item.parentInventory;
        int id=item.uniqueId;
        var shape=item.modifiedShape;
        var cell=(shape.minX,shape.minY,shape.orientation,shape.flipped);
        bool used=false;
        return ()=>
        {
            if (used) return;
            used=true;
            if (!active()) return;
            var shop=EmporiumEntry.Instance;
            if (item.IsDestroyed() || item.uniqueId!=id || item.unitCount!=1 ||
                (!IsFinishedFood(item)&&!IsDrinkBottle(item)) ||
                origin==null || !ReferenceEquals(origin,item.parentInventory) || !origin.childItems.Contains(item) ||
                shop==null || ReferenceEquals(origin,shop.soldElement) || origin.IsRemoveLocked() ||
                !GeneralHelper.IsItemEffectivelyOwned(item) || ItemPinHelper.IsPinned(item) ||
                !item.MayRemove() || item.MaxNumRemove()<1)
            { copy(null); return; }
            var now=item.modifiedShape;
            if (cell!=(now.minX,now.minY,now.orientation,now.flipped) ||
                (IsDrinkBottle(item)?ReadDrinkBottle(item):ReadServing(item)) is not { IsConsumed:false, IsEmpty:false } dish ||
                dish.IsDrink&&dish.DrinkMainAmount<=0)
            { copy(null); return; }
            var card=RecipeMemory.From(dish,SpiceNames,item.identifier==PackagedFoodId);
            MatchRecipe(card,dish);
            copy(card);
        };
    }
}

internal static partial class WallPreview
{
    private static RecipeNotebook? OpenBook =>
        ready && InKitchen && movingParts.Count==0 && root!=null && PlayerStore.HasInstance &&
        ReferenceEquals(owner,PlayerStore.Instance) && CookingGameplay.NotebookEnabled &&
        root.TryGetComponent<RecipeNotebook>(out var book) && book.Open ? book : null;

    // The native rectangle selector polls independently of uGUI. Participate
    // in the first-hit check only for the portion covered by the open sheet.
    internal static bool NotebookSurface(Transform hit) =>
        OpenBook is { } book && book.Contains(hit);

    private sealed class PageSurface : MonoBehaviour
    {
        private void OnEnable() => DoughCapture.Active++;
        private void OnDisable() => DoughCapture.Active--;
    }

    // Let the game handle the hand, modal conversations and any inventory
    // windows in front first. Only an otherwise unused Back closes the book.
    [HarmonyPatch(typeof(StoreUIManager),"CloseTopmostEscapeTarget")]
    private static class CloseNotebook
    {
        private static bool Prepare()=>AccessTools.DeclaredMethod(typeof(StoreUIManager),"CloseTopmostEscapeTarget",
            Type.EmptyTypes)?.ReturnType==typeof(bool);
        private static void Postfix(ref bool __result)
        {
            if (!__result && OpenBook is { } book && book.Back()) __result=true;
        }
    }

    private sealed partial class RecipeNotebook : MonoBehaviour
    {
        private RectTransform page=null!;
        private TMP_Text status=null!,tab=null!;
        private readonly RectTransform[] rows=new RectTransform[RecipeMemory.Limit];
        private readonly TMP_Text[] entries=new TMP_Text[RecipeMemory.Limit],edits=new TMP_Text[RecipeMemory.Limit];
        private readonly TMP_Text[] details=new TMP_Text[RecipeMemory.Limit],pages=new TMP_Text[RecipeMemory.Limit];
        private readonly Image[] editFaces=new Image[RecipeMemory.Limit];
        private readonly RecipeMemory?[] cards=new RecipeMemory?[RecipeMemory.Limit];
        private readonly bool[] damaged=new bool[RecipeMemory.Limit];
        private readonly int[] detail=new int[RecipeMemory.Limit];
        private const int LinesPerPage=3;
        private int generation,remove=-1,sheet;
        private GameObject previous=null!,next=null!;
        private TMP_Text sheetNumber=null!;
        private int unlocked=3;
        private bool appointments;
        private bool VisibleRow(int row)=>!appointments&&row>=0&&row<unlocked&&row/LinesPerPage==sheet;
        private CanvasGroup? underSheet;
        // Only the summary survives the drop. The food is never moved or held.
        private RecipeMemory? replacement;
        internal bool Open => page!=null && page.gameObject.activeInHierarchy;
        private static Dictionary<string,string> Data=>owner!.ModData();
        private static readonly Color32 Ink=TabletStyle.INK;
        private static readonly Color32 Paper=new(197,196,174,255);
        private static readonly Color32 Edge=new(85,76,77,255);
        private static readonly Color32 Margin=new(53,45,57,255);
        private static readonly Color32 Gleam=new(226,224,202,255);
        private static readonly Color32 Shade=new(146,142,131,255);
        private static readonly Color32 Rust=TabletStyle.BARGAIN_RED;

        // Inset rules never own a raycast. Even the paper behind the little
        // page counter handles a single click on the same recipe line.
        private Image Trim(Transform parent,int x,int y,int width,int height,Color32 color)
        {
            var edge=Area(parent,x,y,width,height,color);
            edge.raycastTarget=false;
            return edge;
        }

        private Image Framed(Transform parent,int x,int y,int width,int height,Color32 face,Action? click=null,bool inset=false)
        {
            var image=Area(parent,x,y,width,height,face,click);
            var t=image.rectTransform;
            Trim(t,0,0,width,2,Edge);
            Trim(t,0,0,2,height,Edge);
            Trim(t,0,height-2,width,2,Margin);
            Trim(t,width-2,0,2,height,Margin);
            Trim(t,2,2,width-4,2,inset?Shade:Gleam);
            Trim(t,2,2,2,height-4,inset?Shade:Gleam);
            Trim(t,2,height-5,width-4,3,inset?Gleam:Shade);
            return image;
        }

        private Image Area(Transform parent,int x,int y,int width,int height,Color32 color,Action? action=null)
        {
            var image=Box("recipe",parent,x,y,width,height).gameObject.AddComponent<Image>();
            image.color=color;
            if (action!=null) Wire(image).Click=action;
            return image;
        }

        private static TMP_Text TextOn(Image image,string value,int pixels=20,bool center=false)
        {
            var parent=image.rectTransform;
            var text=Box("text",parent,6,1,(int)parent.sizeDelta.x-12,(int)parent.sizeDelta.y-2)
                .gameObject.AddComponent<TextMeshProUGUI>();
            if (font!=null) text.font=font;
            text.alignment=center ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
            text.enableAutoSizing=true;
            text.fontSizeMin=14;
            text.fontSizeMax=pixels;
            text.raycastTarget=false;
            text.richText=false;
            text.color=Ink;
            text.text=value;
            return text;
        }

        internal void Build()
        {
            var cover=Framed(root!,BookTabLeft,49,160,54,Paper,Toggle);
            var binding=cover.rectTransform;
            Trim(binding,0,0,10,54,Margin);
            for (int y=7;y<46;y+=16)
            {
                Trim(binding,15,y,8,8,Edge);
                Trim(binding,17,y+2,4,4,Margin);
                Trim(binding,0,y+2,19,4,TabletStyle.GREY_FACE);
                Trim(binding,2,y+2,15,2,Paper);
            }
            tab=TextOn(Trim(binding,30,4,124,44,Paper),"厨师手记",22,true);
            Trim(binding,40,42,104,2,Shade);
            page=Framed(root!,400,108,932,276,Margin).rectTransform;
            for (int row=0;row<rows.Length;row++)
            {
                int i=row;
                var line=Area(page,5,5+row%LinesPerPage*80,922,77,Paper);
                line.gameObject.SetActive(row<LinesPerPage);
                Wire(line).Change=step=>Inspect(i,step);
                var t=rows[i]=line.rectTransform;
                Trim(t,0,0,922,2,Gleam);
                Trim(t,0,74,922,3,Shade);
                Trim(t,34,2,2,72,new Color32(168,101,88,255));
                TextOn(Trim(t,0,15,34,40,Paper),(i+1).ToString(),20,true).color=Rust;
                entries[i]=TextOn(Trim(t,42,3,404,34,Paper),"",21);
                Trim(t,48,37,396,1,Shade);
                details[i]=TextOn(Trim(t,42,39,330,33,Paper),"",18);
                details[i].color=Edge;
                pages[i]=TextOn(Trim(t,370,39,80,32,Paper),"",18,true);
                pages[i].color=Rust;
                Trim(t,834,10,2,56,Shade);
                editFaces[i]=Area(t,840,12,76,52,Paper,()=>Edit(i));
                edits[i]=TextOn(editFaces[i],"",18,true);
                BuildMenu(i);
            }
#if COOKING_DINER
            status=TextOn(Area(page,117,244,645,27,Margin,Cancel),"",18,true);
            BuildAppointments();
#else
            status=TextOn(Area(page,5,244,757,27,Margin,Cancel),"",18,true);
#endif
            var prior=Framed(page,766,244,44,27,Paper,()=>Flip(-1));
            previous=prior.gameObject;
            TextOn(prior,"<",18,true);
            sheetNumber=TextOn(Trim(page,812,244,68,27,Margin),"",17,true);
            sheetNumber.color=Paper;
            var after=Framed(page,882,244,44,27,Paper,()=>Flip(1));
            next=after.gameObject;
            TextOn(after,">",18,true);
            status.color=Paper;
            page.gameObject.SetActive(false);
            page.gameObject.AddComponent<PageSurface>();
        }

        partial void BuildMenu(int i);
        partial void RefreshMenu(int i,bool changing);

        private bool Ready() => this!=null && root!=null && transform==root && InKitchen &&
            ready && movingParts.Count==0 && PlayerStore.HasInstance && ReferenceEquals(owner,PlayerStore.Instance) &&
            Application.isFocused && DoughCapture.HandFree && !DoughCapture.Busy &&
            !StoreUIManager.IsAnyTyping() && !CameraOverlayBlocking();

        private Control Wire(Image target)
        {
            var t=target.rectTransform;
            var control=target.gameObject.AddComponent<Control>();
            control.Book=this;
            control.Highlight=Trim(t,2,6,3,(int)t.sizeDelta.y-12,new Color32(57,117,110,255));
            control.Highlight.enabled=false;
            return control;
        }

        // No Selectable/submit binding. A release after a room change, another
        // operation, or a drag crossing a different field must not write a line.
        private sealed class Control : MonoBehaviour,IPointerDownHandler,IPointerClickHandler,
            IBeginDragHandler,IDragHandler,IPointerEnterHandler,IPointerExitHandler,IScrollHandler
        {
            internal RecipeNotebook Book=null!;
            internal Image Highlight=null!;
            internal Action? Click;
            internal Action<int>? Change=null;
            internal Action<bool>? Hint=null;
            private int session,pointer;
            private PointerEventData.InputButton button;
            private bool pressed;

            private bool CanUse(PointerEventData e)=>!e.used && !e.dragging &&
                e.pointerCurrentRaycast.gameObject==gameObject && gameObject.activeInHierarchy &&
                Book.Ready() && !FridgeObscured();

            public void OnPointerDown(PointerEventData e)
            {
                pressed=CanUse(e) && (e.button==PointerEventData.InputButton.Left ||
                    (Change!=null && e.button==PointerEventData.InputButton.Right));
                pointer=e.pointerId;
                button=e.button;
                session=Book.generation;
            }
            public void OnBeginDrag(PointerEventData e)=>pressed=false;
            public void OnDrag(PointerEventData e) { }
            public void OnPointerClick(PointerEventData e)
            {
                bool same=pressed && button==e.button && pointer==e.pointerId && session==Book.generation;
                pressed=false;
                if (!same || !e.eligibleForClick || !CanUse(e)) return;
                int threshold=Math.Max(1,EventSystem.current?.pixelDragThreshold??10);
                if ((e.position-e.pressPosition).sqrMagnitude>=threshold*threshold) return;
                if (Change==null) Click?.Invoke();
                else Change(button==PointerEventData.InputButton.Left?1:-1);
            }
            public void OnScroll(PointerEventData e)
            {
                if (Change==null || pressed || e.scrollDelta.y==0 || !CanUse(e) ||
                    KitchenInput.GetMouseButton(0) || KitchenInput.GetMouseButton(1)) return;
                Change(Math.Sign(e.scrollDelta.y));
                e.Use();
            }
            public void OnPointerEnter(PointerEventData e)
            {
                if (!CanUse(e)) return;
                Highlight.transform.SetAsLastSibling();
                Highlight.enabled=true;
                Hint?.Invoke(true);
            }
            private void ResetPointer()
            {
                pressed=false;
                if (Highlight!=null) Highlight.enabled=false;
            }
            public void OnPointerExit(PointerEventData e) { ResetPointer(); Hint?.Invoke(false); }
            private void OnDisable()=>ResetPointer();
            private void OnApplicationFocus(bool focused) { if (!focused) ResetPointer(); }
            private void OnApplicationPause(bool paused) { if (paused) ResetPointer(); }
        }

        internal bool Back()
        {
            if (!Open || !Ready()) return false;
            if(appointments) { appointments=false; generation++; Refresh(); }
            else if (remove>=0 || replacement!=null) Cancel();
            else Toggle();
            return true;
        }

        private void OnDisable()
        {
            // The bay is a sibling in the native canvas and can outlive this
            // wall. Restore its previous state even during teardown/turns.
            RestoreMask(ref underSheet);
            generation++;
            replacement=null;
            remove=-1;
            appointments=false;
            if (page!=null) page.gameObject.SetActive(false);
            if (tab!=null) tab.text="厨师手记";
        }

        private void Toggle()
        {
            bool next=!Open;
            generation++;
            replacement=null;
            remove=-1;
            appointments=false;
            page.gameObject.SetActive(next);
            tab.text=next ? "合上手记" : "厨师手记";
            // The sheet [400,1332) x [108,384) covers the whole inset rack
            // [456,1288) x [182,342). A bare Image cannot shield TreeNodeRender
            // hits in that independent native layer. Leave all other bays live.
            if (!next)
            {
                RestoreMask(ref underSheet);
#if COOKING_DINER
                NoticeOnCover();
#endif
                return;
            }
            if (wall.Has(Fixture.Shelf)) MaskForKitchen(rack?.Window.rectTransform,ref underSheet);
            page.SetAsLastSibling();
            Array.Clear(detail,0,detail.Length);
            Refresh();
        }

        private void Flip(int direction)
        {
            if(!Open||!Ready()||remove>=0||direction==0)return;
#if COOKING_DINER
            if(appointments)
            {
                if(bookingSheet+direction<0)return;
                generation++;
                bookingSheet+=direction;
                Refresh();
                return;
            }
#endif
            int after=Math.Clamp(sheet+direction,0,(unlocked-1)/LinesPerPage);
            if(sheet==after)return;
            generation++;
            sheet=after;
            Refresh();
        }

        private void Cancel()
        {
            if (replacement==null && remove<0) return;
            generation++;
            replacement=null;
            remove=-1;
            Refresh();
        }

        private static string OneLine(string text)=>text.Replace("\r","").Replace("\n"," ");
        private static string Caption(string name,int limit=22)
        {
            string clean=OneLine(name);
            if (clean.Length<=limit) return clean;
            int take=limit-1;
            return clean.Substring(0,char.IsHighSurrogate(clean[take-1])?take-1:take)+"…";
        }

        // Each line is paged in place, including long names and lists of
        // seasonings. Never spill text under the adjacent price field.
        private static IEnumerable<string> ShortLines(string value)
        {
            string line=OneLine(value);
            while (true)
            {
                // Latin numbers and spaces occupy less room than CJK.
                int take=0,width=0,separator=0;
                while (take<line.Length)
                {
                    char c=line[take];
                    width+=c==' ' ? 2 : c<128 ? 4 : 6;
                    if (width>114) break;
                    if (c=='、') separator=take+1;
                    take++;
                }
                if (take==line.Length) break;
                if (separator>=8) take=separator;
                if (char.IsHighSurrogate(line[take-1])) take--;
                yield return line.Substring(0,take);
                line=line.Substring(take);
            }
            if (line.Length>0) yield return line;
        }

        private void Refresh(string note="")
        {
            unlocked=CookingGameplay.AvailableRecipes(Data);
            int total=(unlocked+LinesPerPage-1)/LinesPerPage;
            sheet=Math.Clamp(sheet,0,total-1);
            previous.SetActive(sheet>0&&remove<0);
            next.SetActive(sheet+1<total&&remove<0);
            sheetNumber.text=total==1?"":$"{sheet+1}/{total}";
            for (int i=0;i<rows.Length;i++)
            {
                var visible=VisibleRow(i);
                rows[i].gameObject.SetActive(visible);
                if(!visible)continue;
                var card=cards[i]=CookingGameplay.ReadRecipe(Data,i,out damaged[i]);
                bool choosing=replacement!=null;
                string content=damaged[i]?"这条手记读不清，原文已保留。":"空白";
                if (card!=null)
                {
                    IEnumerable<string> components=card.Details();
                    string title=OneLine(card.Name);
                    if (title.Length>11)
                    {
                        components=components.Append("菜名　"+title);
                        title=Caption(title,11);
                    }
                    string taste=OneLine(card.Taste.Describe());
                    content=$"{title}　{card.Score}分";
                    if (content.Length+taste.Length<=23) content+="　"+taste;
                    else components=components.Prepend("口味　"+taste);
                    var lines=components.SelectMany(ShortLines).ToArray();
                    if (detail[i]<0) detail[i]=lines.Length-1;
                    int p=detail[i]%=lines.Length;
                    details[i].text=lines[p];
                    pages[i].text=$"{p+1}/{lines.Length} >";
                }
                else { details[i].text=""; pages[i].text=""; }
                entries[i].text=content;
                editFaces[i].color=remove==i ? Rust : Paper;
                edits[i].color=remove==i ? Gleam : choosing ? Rust : Edge;
                edits[i].text=damaged[i] || card==null ? "" : choosing ? "替换" : remove==i ? "确认" : "清除";
                RefreshMenu(i,choosing || remove>=0);
            }
#if COOKING_DINER
            if(RefreshAppointments(note))return;
#endif
            status.text=note!="" ? note : replacement!=null ? $"用{Caption(replacement.Name)}替换哪一条？点这里取消" :
                remove>=0 ? $"清除第 {remove+1} 条做法？熟客仍记得上次的菜。点这里取消" :
                $"可记 {unlocked} 道。拖入成菜或封装饮品，原物保留。点菜名看用料。";
        }

        private void Inspect(int i,int step)
        {
            if (!VisibleRow(i)||replacement!=null || remove>=0) return;
            if (cards[i]==null) return;
            detail[i]+=step;
            Refresh();
        }

        private void Edit(int i)
        {
            if (!VisibleRow(i)||damaged[i] || cards[i]==null) return;
            if (replacement==null && remove!=i) { generation++; remove=i; Refresh(); return; }
            bool cleared=replacement==null;
            bool saved=CookingGameplay.SaveRecipe(Data,i,cards[i]!.Revision,replacement);
            detail[i]=0;
            replacement=null;
            remove=-1;
            generation++;
            Refresh(!saved?"手记有变化，请重试。" : cleared?"已清除这条做法。":"已替换这条做法。");
        }

        internal int Row(Transform hit)
        {
            for (int i=0;i<rows.Length;i++) if (VisibleRow(i)&&hit.IsChildOf(rows[i])) return i;
            return -1;
        }

        internal bool Contains(Transform hit) => hit.IsChildOf(page);
        internal void RejectGroup() => status.text=appointments?"请回菜谱登记新菜。":"一次只抄一道菜。";
        internal Action Drop(GameItemElement item,int row,Func<bool> foreground)
        {
            int session=generation;
            if(appointments)return ()=>
            {
                if(session==generation&&ReferenceEquals(OpenBook,this))status.text="预约只记订单。请回菜谱登记新菜。";
            };
            return CookingGameplay.RecipeDrop(item,
                ()=>session==generation && ReferenceEquals(OpenBook,this) && Application.isFocused &&
                    !KitchenInput.Covered && !CameraOverlayBlocking() && !FridgeObscured() && foreground(),card=>
                {
                    if (card==null || !VisibleRow(row) || damaged[row]) { status.text="把自己的一份成菜或一杯封装饮品拖到手记行。"; return; }
                    generation++;
                    replacement=null;
                    remove=-1;
                    if (cards[row]!=null) { replacement=card; Refresh(); return; }
                    Refresh(CookingGameplay.SaveRecipe(Data,row,0,card) ? $"已记下{Caption(card.Name)}。" : "这行有变化，请重试。");
                });
        }
    }
}
#endif
