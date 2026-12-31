using UnityEngine;
using UnityEngine.UI;

namespace ProbablyStolenCooking.Integration;

internal static partial class CookingUi
{
    // Slots keep their own stock drag handler. The frame reserves the drop area
    // even before an item is present. A 2x2 slot is 32 px plus the intake rim.
    internal static MachineryStack NativeSlot(PixelElement slot,int width=40,int height=40)
    {
        var outer=Stack(true,0,MachineHelper.WrapInIntake(slot));
        outer.ResizePixels(width,height);
        return outer;
    }

    internal static MachineryStack SlotRows(GameSlotInventory[] slots,int columns,int width=40,int height=40)
    {
        var rows=Stack(true,1);
        for(int i=0;i<slots.Length;i+=columns)
        {
            var row=Stack(false,1);
            for(int j=i;j<Math.Min(i+columns,slots.Length);j++)
                row.Add(NativeSlot(slots[j],width,height));
            rows.Add(row);
        }
        return rows;
    }

    // Disabled stock buttons still expose their tooltip. State changes must
    // never remove the control or move the adjacent inventory under the hand.
    internal static void Command(MachineryButton button,string? blocked,string hint)
    {
        bool disabled=blocked!=null;
        string description=string.IsNullOrWhiteSpace(blocked)?hint:blocked+"\n"+hint;
        if(button.description!=description)button.SetDescription(description);
        button.SetDisabled(disabled);
    }

#if COOKING_WALL
    // The native red / green drop border is drawn over the food. Its image
    // never takes the pointer away from the original button or slot.
    private sealed class SlotBorder
    {
        private readonly Image line;
        private bool hover;
        private RenderHandler.BackgroundColor preview,shown;
        internal SlotBorder(Image image)
        {
            line=image;
            line.raycastTarget=false;
            line.type=Image.Type.Sliced;
            line.color=Color.white;
            line.enabled=false;
        }
        internal void Hover(bool value){hover=value;Paint();}
        internal void Preview(RenderHandler.BackgroundColor value){preview=value;Paint();}
        private void Paint()
        {
            var next=preview!=RenderHandler.BackgroundColor.None ? preview :
                hover?RenderHandler.BackgroundColor.White:RenderHandler.BackgroundColor.None;
            if(next==shown || line==null)return;
            shown=next;
            if(next==RenderHandler.BackgroundColor.None)line.enabled=false;
            else RenderHandler.current.SetHighlightColor(line,next,RenderHandler.BackgroundType.Border);
        }
    }
#endif
}
