namespace ReferenceDesk;
public static class BoardLayout
{
    public static void PackTight(IReadOnlyList<BoardItem> items)
    {
        if(items.Count==0)return;double left=items.Min(i=>i.X),top=items.Min(i=>i.Y),height=items.Average(i=>Math.Max(84,i.Height));
        int columns=Math.Max(1,(int)Math.Ceiling(Math.Sqrt(items.Count)));double x=left,y=top;
        for(int index=0;index<items.Count;index++){var item=items[index];if(index>0&&index%columns==0){x=left;y+=height;}double ratio=item.Width/Math.Max(84,item.Height);item.Width=Math.Clamp(height*ratio,90,3000);item.Height=height;item.X=x;item.Y=y;x+=item.Width;}
    }
    public static void Arrange(IReadOnlyList<BoardItem> items, string mode)
    {
        int columns = mode == "横向排列" ? Math.Max(1, items.Count) : mode == "纵向排列" ? 1 : Math.Max(1, (int)Math.Ceiling(Math.Sqrt(items.Count)));
        double x = 40, y = 40, rowHeight = 0;
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0 && i % columns == 0) { x = 40; y += rowHeight + 24; rowHeight = 0; }
            var item = items[i]; item.X = x; item.Y = y;
            x += item.Width + 24; rowHeight = Math.Max(rowHeight, item.Height > 0 ? item.Height : 220);
        }
    }
}
