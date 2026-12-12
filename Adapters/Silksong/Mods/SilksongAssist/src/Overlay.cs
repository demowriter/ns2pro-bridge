using System;
using System.Globalization;
using UnityEngine;

namespace SilkAssist
{
    public sealed partial class Assist
    {
        private Font uiFont;
        private GUIStyle label, field;
        private string xInput = "", yInput = "";
        private bool refreshFields;
        private const float W = 488, H = 612, Gap = 12;

        private static readonly Color
            Ink = new Color32(16, 23, 35, 249), Line = new Color32(60, 75, 93, 255),
            Row = new Color32(29, 40, 56, 255), Hover = new Color32(44, 60, 79, 255),
            Text = new Color32(238, 242, 242, 255), Muted = new Color32(161, 181, 201, 255),
            Mint = new Color32(128, 230, 199, 255), Teal = new Color32(26, 65, 66, 255),
            Gold = new Color32(243, 205, 147, 255), Dark = new Color32(12, 19, 30, 255);

        private void PrepareGui()
        {
            if (label != null) return;
            uiFont = Font.CreateDynamicFontFromOSFont(
                new [] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Arial" }, 18);
            label = new GUIStyle(GUIStyle.none) { font = uiFont ? uiFont : GUI.skin.label.font,
                clipping = TextClipping.Clip, richText = false, wordWrap = false };
            field = new GUIStyle(label) { fontSize = 16, alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(10, 8, 0, 0) };
            field.normal.textColor = field.focused.textColor = field.hover.textColor = field.active.textColor = Text;
        }

        private static void Fill(Rect r, Color color)
        {
            var was = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = was;
        }

        private void Write(float x, float y, float width, float height, string text, int size,
            Color color, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
        {
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.alignment = align;
            label.normal.textColor = color;
            GUI.Label(new Rect(x,y,width,height), text, label);
        }

        private static bool Over(Rect rect) => rect.Contains(Event.current.mousePosition);

        private bool Button(float x, float y, float w, float h, string title, bool chosen = false,
            bool valid = true, int size = 15)
        {
            var rect = new Rect(x,y,w,h);
            bool hot = valid && Over(rect);
            Fill(rect, !valid ? Dark : hot ? Hover : chosen ? Teal : Row);
            Write(x + 3, y, w - 6, h, title, size, !valid ? Line : chosen ? Mint : hot ? Color.white : Text, TextAnchor.MiddleCenter);
            if (!valid || !GUI.Button(rect, GUIContent.none, GUIStyle.none)) return false;
            GUI.FocusControl(null);
            return true;
        }

        private string Edit(float x, float y, float w, string name, string value, int limit, string hint = "")
        {
            var rect = new Rect(x, y, w, 34);
            Fill(rect, Dark);
            bool focused = GUI.GetNameOfFocusedControl() == name;
            Fill(new Rect(x, y + 33, w, 1), focused ? Mint : Line);
            GUI.SetNextControlName(name);
            value = GUI.TextField(rect, value, limit, field);
            if (!focused && value.Length == 0) Write(x+10,y,w-18,34,hint,15,Muted);
            return value;
        }

        private static void Backdrop()
        {
            Fill(new Rect(0,0,W,H),Line);
            Fill(new Rect(1,1,W-2,H-2),Ink);
            Fill(new Rect(22,0,50,2),Mint);
            Fill(new Rect(22,64,W-44,1),Line);
        }

        private void Switch(float y, Feature bit, KeyCode key, string name, string detail)
        {
            var rect = new Rect(22, y, W - 44, 56);
            bool on = Has(bit);
            Fill(rect, Over(rect) ? Hover : on ? Teal : Row);
            if (on) Fill(new Rect(rect.x,y,3,rect.height),Mint);
            Fill(new Rect(35, y+13, 40, 30), Dark);
            Write(35,y+13,40,30,key.ToString(),15,on ? Mint : Muted,TextAnchor.MiddleCenter,true);
            Write(90,y+4,285,26,name,18,Text,TextAnchor.MiddleLeft,true);
            Write(90,y+29,298,22,detail,14,Muted);
            Write(375,y,37,56,on ? "开启" : "关闭",14,on ? Mint : Muted);
            Fill(new Rect(415,y+20,34,16), on ? Mint : Line);
            Fill(new Rect(on ? 435 : 417,y+22,12,12), on ? Teal : Text);
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none)) HandleKey(key);
        }

        private void DrawPanel()
        {
            Backdrop();
            Write(22,9,138,48,"丝路助手",26,Text,TextAnchor.MiddleLeft,true);
            Write(151,13,150,42,"SILK  /  1.0",14,Mint);
            if (Button(362,16,104,33,"F1   收起")) { SetPanel(false); return; }
            Switch(78,Feature.Health,KeyCode.F2,"锁血","保留受击反馈和陷阱复位");
            Switch(140,Feature.Energy,KeyCode.F3,"无限体力","自动补满丝线，已学冲刺可连用");
            Switch(202,Feature.Jumps,KeyCode.F4,"无限二段跳","空中再次按跳跃键，无需解锁");
            Switch(264,Feature.Travel,KeyCode.F5,"任意传送","收起面板后，按住 Ctrl 并点右键");

            var h = HeroController.UnsafeInstance;
            var gm = GameManager.UnsafeInstance;
            if (!h || !gm) return;
            var pos = h.gameObject.transform.position;
            if (refreshFields)
            {
                refreshFields = false;
                GUI.FocusControl(null);
                xInput = pos.x.ToString("0.00",CultureInfo.InvariantCulture);
                yInput = pos.y.ToString("0.00",CultureInfo.InvariantCulture);
            }
            var go = Has(Feature.Travel);
            Write(22,331,260,32,gm.sceneName,17,Mint,TextAnchor.MiddleLeft,true);
            Write(271,331,194,32,$"X {pos.x:0.0}    Y {pos.y:0.0}",15,Muted,TextAnchor.MiddleRight);
            Write(23,371,20,34,"X",16,Muted);
            xInput = Edit(45,371,99,"silkX",xInput,10);
            Write(159,371,20,34,"Y",16,Muted);
            yInput = Edit(180,371,99,"silkY",yInput,10);
            if (Button(292,371,174,34,"传送到坐标",false,go)) WarpCoordinates();

            if (Button(22,417,140,36,"F6   标记",false,go)) HandleKey(KeyCode.F6);
            if (Button(170,417,144,36,"F7   回标记",false,go && mark!=null)) HandleKey(KeyCode.F7);
            if (Button(322,417,144,36,"F8   返回",false,go && previous!=null)) HandleKey(KeyCode.F8);
            string markLabel = mark?.Point != null ?
                $"当前标记    {mark.Scene}   ({mark.Point.Value.x:0.0}, {mark.Point.Value.y:0.0})" : "尚未标记位置    /    标记在退出存档后清除";
            Write(23,459,439,26,markLabel,14,Muted);
            if (Button(22,493,444,41,go ? (atlasOpen ? "收起房间列表" : "选择房间与入口   >") : "按 F5 开启传送", go, true,17))
            {
                if (go) ToggleAtlas(); else HandleKey(KeyCode.F5);
            }
            Fill(new Rect(22,550,W-44,1),Line);
            Write(22,562,270,35,gm.isPaused ? "游戏已暂停，继续后可传送" : "面板不会暂停游戏",14,Gold);
            if (Button(308,562,158,34,"F10   全部关闭")) HandleKey(KeyCode.F10);
        }

        private void DrawAtlas()
        {
            Backdrop();
            Write(22,9,230,48,"房间传送",24,Text,TextAnchor.MiddleLeft,true);
            Write(232,10,234,46,$"{results.Count} 个房间",15,Mint,TextAnchor.MiddleRight);
            var next = Edit(22,78,287,"silkRoom",search,50,"搜索区域名或房间编号");
            if (next != search) { search = next; FilterRooms(); }
            if (Button(315,78,46,34,"清空",false,true,14)) { search=""; FilterRooms(); }
            if (Button(368,78,98,34,visitedOnly ? "仅已到访" : "全部房间",visitedOnly))
            { visitedOnly=!visitedOnly; FilterRooms(); }
            if (Button(22,121,38,32,"<")) { zoneIndex=(zoneIndex+zones.Count-1)%zones.Count; FilterRooms(); }
            if (Button(68,121,350,32,zones[zoneIndex]+"     "+(zoneIndex+1)+" / "+zones.Count))
            { zoneIndex=0; FilterRooms(); }
            if (Button(426,121,40,32,">")) { zoneIndex=(zoneIndex+1)%zones.Count; FilterRooms(); }

            int pages = Math.Max(1,(results.Count+PageLength-1)/PageLength);
            if (Event.current.type == EventType.ScrollWheel && Over(new Rect(22,163,444,276)))
            {
                page = Mathf.Clamp(page + (Event.current.delta.y > 0 ? 1 : -1),0,pages-1);
                selection = -1;
                Event.current.Use();
            }
            if (results.Count == 0) Write(22,235,444,56,"没有匹配的房间",16,Muted,TextAnchor.MiddleCenter);
            for (int i=0; i<PageLength; i++)
            {
                int index = page*PageLength+i;
                if (index>=results.Count) break;
                var item=results[index];
                float y=164+39*i;
                bool chosen=selection==index;
                var rect=new Rect(22,y,444,35);
                Fill(rect, chosen ? Teal : Over(rect) ? Hover : Row);
                Write(32,y,114,35,item.Zone,14,chosen ? Mint : Muted);
                Write(146,y,244,35,item.Name,15,Text);
                bool here = GameManager.UnsafeInstance.sceneName==item.Name;
                Write(386,y,67,35,here ? "当前" : item.Visited ? "到访过" : "未到访",13,
                    here ? Gold : item.Visited ? Mint : Muted,TextAnchor.MiddleRight);
                if (GUI.Button(rect,GUIContent.none,GUIStyle.none)) { selection=index; gateIndex=0; GUI.FocusControl(null); }
            }
            if (Button(22,443,91,32,"上一页",false,page>0)) { page--; selection=-1; }
            Write(116,443,256,32,$"第 {page+1} / {pages} 页",15,Muted,TextAnchor.MiddleCenter);
            if (Button(375,443,91,32,"下一页",false,page+1<pages)) { page++; selection=-1; }
            Fill(new Rect(22,487,444,1),Line);
            var room = selection>=0 && selection<results.Count ? results[selection] : null;
            if (room == null)
            {
                Write(22,492,444,60,"先选房间，再选择入口",16,Muted,TextAnchor.MiddleCenter);
            }
            else
            {
                int count = room.Gates.Length;
                if (Button(22,504,36,36,"<",false,count>1)) gateIndex=(gateIndex+count-1)%count;
                if (Button(249,504,36,36,">",false,count>1)) gateIndex=(gateIndex+1)%count;
                Write(60,504,187,36,room.Gates[gateIndex]+"  ("+(gateIndex+1)+"/"+count+")",15,Text,TextAnchor.MiddleCenter);
                if (Button(294,504,172,36,"传送至入口",true) && ReadyToWarp())
                    GoTo(new Destination(room.Name,room.Gates[gateIndex]),"请选择房间");
            }
            Write(22,551,444,45,"提前进入未到访区域可能触发剧情或自动存档。",14,Gold);
        }

        private void OnGUI()
        {
            bool message = !string.IsNullOrEmpty(notice) && Time.unscaledTime < noticeUntil;
            if (!panel && !message && !aiming) return;
            PrepareGui();
            var matrix = GUI.matrix;
            var color = GUI.color;
            var depth = GUI.depth;
            try
            {
                GUI.depth = -10000;
                GUI.color = Color.white;
                float scale = Mathf.Min(Screen.height / 760f, Screen.width / 1050f, 2.5f);
                if (scale <= 0) return;
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
                float sw=Screen.width/scale, sh=Screen.height/scale;
                if (panel)
                {
                    float x=atlasOpen ? (sw-W*2-Gap)/2 : 28;
                    float y=(sh-H)/2;
                    GUI.BeginGroup(new Rect(x,y,W,H));
                    try { DrawPanel(); } finally { GUI.EndGroup(); }
                    if (panel && atlasOpen)
                    {
                        GUI.BeginGroup(new Rect(x+W+Gap,y,W,H));
                        try { DrawAtlas(); } finally { GUI.EndGroup(); }
                    }
                }
                if (message || aiming)
                {
                    string text=message ? notice : "右键传送到鼠标位置    /    松开 Ctrl 取消";
                    float width=Mathf.Min(sw-20,Mathf.Clamp(text.Length*17+55,265,790));
                    float y=sh-58;
                    Fill(new Rect((sw-width)/2,y,width,40),Ink);
                    Fill(new Rect((sw-width)/2,y,3,40),Mint);
                    Write((sw-width)/2+8,y,width-16,40,text,16,Text,TextAnchor.MiddleCenter);
                }
            }
            finally { GUI.matrix=matrix; GUI.color=color; GUI.depth=depth; }
        }
    }
}
