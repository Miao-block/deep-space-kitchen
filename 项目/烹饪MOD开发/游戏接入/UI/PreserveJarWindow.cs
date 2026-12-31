#if COOKING_WALL
namespace ProbablyStolenCooking.Integration;
internal static partial class CookingUi
{
    internal static PixelWindow PreserveWindow(GameItem item,CookingGameplay.PreserveJar jar)
    {
        var view=new PreserveView(item,jar);
        var w=MachineHelper.CreateMachineryWindow(true,MachineHelper.Panel("主料",jar.Main,"preserve_main",true),
            MachineHelper.Panel("辅料",jar.Side,"preserve_side",true),MachineHelper.Panel("罐盖",view.Controls,"preserve_cover",false));
        w.SetTitle(item.name);Attach(w,view);
        w.openCallback+=view.Open;
        return w;
    }
    private sealed class PreserveView:WindowView
    {
        private readonly CookingGameplay.PreserveJar jar;
        private readonly MachineryButton cover;
        private string lastResult="";
        private readonly SlotImage vessel=new(32);
        private readonly SlotImage contents=new(12);
        private readonly UnityEngine.UI.Image latch, label;
        internal readonly MachineryStack Controls;
        private static UnityEngine.UI.Image Overlay(MachineryText surface,string key)
        {
            var node=TreeNodeRender.Instantiate().SetParent(surface.handler);
            MachineryStyle.Place(node,0,0,32,32);
            var image=node.image;
            image.raycastTarget=false;
            image.color=UnityEngine.Color.white;
            if(ModLoader.Mods.Find(m=>m.Manifest.ID==ModEntry.Id)?.Sprites.TryGetValue(key,out var sprite)==true)
                image.sprite=sprite;
            image.enabled=false;
            return image;
        }
        internal PreserveView(GameItem owner,CookingGameplay.PreserveJar jar):base(owner)
        {
            this.jar=jar;
            cover=new MachineryButton("扣盖",()=>{lastResult=jar.Act(StoreStation.GetDayCounter());Refresh();},72,20);
            vessel.ShowModSprite(CookingGameplay.PreserveJarId);
            contents.Cell.handler.SetParent(vessel.Cell.handler);
            MachineryStyle.Place(contents.Cell.handler,10,15,12,12);
            latch=Overlay(vessel.Cell,"cooking_preserve_latch");
            label=Overlay(vessel.Cell,"cooking_preserve_ready");
            Controls=Stack(true,2,vessel.Cell,cover);
        }
        internal void Open()
        {
            int day=StoreStation.GetDayCounter();
            lastResult=jar.Inspect(day)==CookingGameplay.PreserveJar.Status.Mature?jar.Act(day):"";
            Refresh();
        }
        internal override void Refresh()
        {
            int day=StoreStation.GetDayCounter();
            string hint=jar.Hint(day);
            var status=jar.Inspect(day);
            contents.Show(jar.Main.childItem);
            latch.enabled=latch.sprite!=null && status is (CookingGameplay.PreserveJar.Status.Waiting or CookingGameplay.PreserveJar.Status.Mature or CookingGameplay.PreserveJar.Status.Damaged);
            label.enabled=label.sprite!=null && status is (CookingGameplay.PreserveJar.Status.Product or CookingGameplay.PreserveJar.Status.Mature);
            bool ready=status is CookingGameplay.PreserveJar.Status.CanSeal or CookingGameplay.PreserveJar.Status.Damaged or CookingGameplay.PreserveJar.Status.Mature;
            string caption=status switch
            {
                CookingGameplay.PreserveJar.Status.Damaged=>"解扣取回",
                CookingGameplay.PreserveJar.Status.NoDay=>"等待营业日",
                CookingGameplay.PreserveJar.Status.Missing when jar.Main.childItem==null=>"缺主料",
                CookingGameplay.PreserveJar.Status.Missing when jar.Side.childItem==null=>"缺辅料",
                _=>Compact(hint,8)
            };
            if(cover.text!=caption)cover.SetText(caption);
            // Do not leave an old latch status or the last recipe on a newly loaded pair.
            if(status is not (CookingGameplay.PreserveJar.Status.CanSeal or CookingGameplay.PreserveJar.Status.Mature)
                || lastResult is "明早可取" or "可取出" or "已解扣，请取回配料")lastResult="";
            string description=string.IsNullOrEmpty(lastResult) || lastResult==hint ? hint : hint+" · "+lastResult;
            if(status==CookingGameplay.PreserveJar.Status.Missing && (jar.Main.childItem==null || jar.Side.childItem==null))
                description="主料、辅料各放一份。扣盖后次日开罐。";
            Command(cover,ready?null:caption,caption==description?"主料与辅料留在原格。":description);
        }
    }
}
#endif
