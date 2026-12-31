#if COOKING_WALL
using UnityEngine;
using UnityEngine.EventSystems;
namespace ProbablyStolenCooking.Integration;
internal sealed partial class DoughPad:IPointerEnterHandler,IPointerExitHandler
{
    private static DoughPad? cursorOwner;
    private static Texture2D? palm,grip;
    private bool pointerIn,pressed;
    public void OnPointerEnter(PointerEventData e){pointerIn=true;RefreshHand();}
    public void OnPointerExit(PointerEventData e){pointerIn=false;ResetHand();}
    private void ResetHand()
    {
        if(!ReferenceEquals(cursorOwner,this))return;
        UnityEngine.Cursor.SetCursor(null,Vector2.zero,CursorMode.Auto);
        cursorOwner=null;
    }
    private void RefreshHand()
    {
        if(!pointerIn || !Application.isFocused || KitchenInput.Overridden || !Free ||
           !UnityEngine.Cursor.visible || line==null || !line.WindowActive || !line.Ready ||
           line.Batch.IsEmpty || line.Batch.Covered || !line.Batch.HandMode ||
           Tool!="hand" || ItemSelectHandler.current?.IsEquipped==true ||
           !RectTransformUtility.ScreenPointToLocalPointInRectangle(image.rectTransform,KitchenInput.Position,null,out var local) ||
           !Map(local,out _,false))
        {ResetHand();return;}
        bool down=held!=null;
        if(ReferenceEquals(cursorOwner,this) && down==pressed)return;
        pressed=down;
        if(down && grip==null)grip=Hand(true);
        if(!down && palm==null)palm=Hand(false);
        UnityEngine.Cursor.SetCursor(down?grip:palm,Fingertip,CursorMode.Auto);
        cursorOwner=this;
    }
    // One hotspot for the whole gesture. Keeping the crease of the palm
    // over this point used to obscure both the grain and its turn-back line.
    private static readonly Vector2 Fingertip=new(10,3);

    internal static void ReleaseHands()
    {
        if(!ReferenceEquals(cursorOwner,null))
            UnityEngine.Cursor.SetCursor(null,Vector2.zero,CursorMode.Auto);
        cursorOwner=null;
        if(palm!=null)Destroy(palm);
        if(grip!=null)Destroy(grip);
        palm=grip=null;
    }

    private static Texture2D Hand(bool pressed)
    {
        // Rows run from the top edge, in the same space as Unity's hotspot.
        string[] rows=pressed?new[]{
            "       ####",
            "      #LLLs#",
            "     #LLllms###",
            "     #lllmssLLm###",
            "     #llmm#LLlmsLLm##",
            "     #lmmm#lllm#lllmLs#",
            "      #lms#llmm#lllm#lm#",
            "      #lmssllms#llmm#mm#",
            "   ###slmm#lmms#lmms#ms#",
            "  #LLmsmmmssmmssmmmssms#",
            " #LLlmmsmmmmsmmmsmmmmms#",
            " #llmssmmlmmmmmmmmmmsms#",
            "  #lmsmmlmmllllllllmmss#",
            "   #lmmlmlllllllllmmms#",
            "    #lmmllllllllllmmms#",
            "     #mmmlmlllllmmmms#",
            "      #smmmmmmmmmmms#",
            "       #ssmmmmmmmss#",
            "        #sssssssss#"
        }:new[]{
            "       ###",
            "      #LLls#",
            "      #Lllm#",
            "      #llmm#",
            "      #lmmm# ###",
            "      #lmmm##LLms#",
            "      #lmms#lllm# ###",
            "      #lmms#llmm##LLms#",
            "      #lmmm#lmms#lllm#",
            "      #lmmm#lmms#llmm###",
            "      #lmmm#lmm#lmms#Llm#",
            "  ### #lmms#lmm#lmms#llm#",
            " #LLms#lmmmmlmmmlmms#lm#",
            " #Lllmsmmlmmmmmmmmmm#mm#",
            "  #llmssmlmmmmmmmmmmmms#",
            "   #llmmmllllllllmmmsms#",
            "    #lmmllllllllllmmmss#",
            "     #mmmllllllllmmmms#",
            "      #mmmmlmllllmmms#",
            "       #ssmmmmmmmmss#",
            "        #ssssssssss#",
        };
        string[] cuff={
            "        ###########",
            "        #aaabbbbccc##",
            "        #accaaaaabbbc#",
            "        #abbbccbbcccc#",
            "        #bbbc#L#ccc##",
            "        #bcc########",
            "        ####"
        };
        var pixels=new Color32[32*32];
        void Row(int y,string row)
        {
            for(int x=0;x<row.Length;x++)
            {
                int col=row[x] switch
                {
                    '#'=>0x281f30,'s'=>0x804e47,'m'=>0xae7358,
                    'l'=>0xca936c,'L'=>0xe8c28e,'a'=>0x94aaa0,
                    'b'=>0x587471,'c'=>0x374450,_=>0
                };
                if(col!=0)pixels[(31-y)*32+x+3]=new Color32((byte)(col>>16),(byte)(col>>8),(byte)col,255);
            }
        }
        for(int y=0;y<rows.Length;y++)Row(y+2,rows[y]);
        for(int y=0;y<cuff.Length;y++)Row(y+2+rows.Length,cuff[y]);
        var tex=new Texture2D(32,32,TextureFormat.RGBA32,false)
            {filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
        tex.SetPixels32(pixels);tex.Apply(false,false);
        return tex;
    }
}
#endif
