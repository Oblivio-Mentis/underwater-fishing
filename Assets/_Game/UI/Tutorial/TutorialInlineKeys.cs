using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using Key = Raid.UI.HudInputGlyph.Control;

namespace Raid.UI
{
    // TMP performs the line layout, including one reserved character per key.
    // The existing HUD glyph is centred on that character after text wrapping.
    sealed class TutorialInlineKeys
    {
        sealed class KeySlot
        {
            internal HudInputGlyph glyph;
            internal string token, path;
            internal Key key;
            internal InputAction action;
            internal int sourceIndex;
        }
        readonly TMP_Text caption;
        readonly List<KeySlot> slots = new();
        string source;
        int count;

        internal TutorialInlineKeys(TMP_Text caption) => this.caption=caption;
        static bool Resolve(string token, out Key key, out InputAction action)
        {
            var c = UiRoot.Instance?.Context;
            action = null;
            switch(token)
            {
                case "primary": key=Key.Left; action=c?.Harpoon?.FireBinding; return true;
                case "slot": key=Key.One; action=c?.Harpoon?.FirstSlotBinding; return true;
                case "rescue": key=Key.F; action=c?.Rescue?.RescueBinding; return true;
                // Physical panels and cage gestures consume the raw primary pointer.
                case "airlockAction": case "cargoLoad": case "cargoDispatch": key=Key.Left; return true;
                default: key=Key.None; return false;
            }
        }
        static string Path(InputAction action) => action!=null && action.bindings.Count>0 ? action.bindings[0].effectivePath : null;
        internal bool Update(string text)
        {
            text ??= "";
            bool rebuild = source!=text;
            for (int i=0;!rebuild && i<count;i++)
            {
                var s=slots[i];
                Resolve(s.token,out _,out var action);
                rebuild = action!=s.action || Path(action)!=s.path;
            }
            if (!rebuild) return false;
            source=text;
            count=0;
            if (text.IndexOf('{')<0) caption.text=text;
            else
            {
                var result=new StringBuilder(text.Length+48);
                int start=0;
                while (start<text.Length)
                {
                    int open=text.IndexOf('{',start);
                    int close=open>=0 ? text.IndexOf('}',open+1) : -1;
                    if (close<0) { result.Append(text,start,text.Length-start); break; }
                    result.Append(text,start,open-start);
                    string token=text.Substring(open+1,close-open-1);
                    start=close+1;
                    if (!Resolve(token,out var key,out var action)) { result.Append(text,open,start-open); continue; }
                    if (count==slots.Count)
                    {
                        var rect=UiKit.Node(caption.transform,"Клавиша");
                        var glyph=rect.gameObject.AddComponent<HudInputGlyph>();
                        glyph.legend=UiKit.Label(rect,"Назначение","",19,Color.white);
                        glyph.Initialize();
                        slots.Add(new KeySlot{glyph=glyph});
                    }
                    var slot=slots[count++];
                    slot.glyph.gameObject.SetActive(true);
                    slot.token=token; slot.key=key; slot.action=action; slot.path=Path(action);
                    float width=slot.glyph.Set(key,action);
                    slot.glyph.rectTransform.sizeDelta=new Vector2(width,30);
                    slot.glyph.rectTransform.localScale = Vector3.one * 1.45f;
                    result.Append("<mspace=").Append((width * 1.45f).ToString("0.#",CultureInfo.InvariantCulture)).Append("><color=#FFFFFF00>");
                    slot.sourceIndex=result.Length;
                    result.Append("M</color></mspace>");
                    if ((slot.path!=null ? HudKeyLabel.MouseControl(slot.path) : key)==Key.Left) result.Append(" ЛКМ");
                }
                caption.text=result.ToString();
            }
            for (int i=count;i<slots.Count;i++) slots[i].glyph.gameObject.SetActive(false);
            return true;
        }

        internal void Place()
        {
            if (count==0) return;
            caption.ForceMeshUpdate();
            var info=caption.textInfo;
            int k=0;
            for (int i=0;i<info.characterCount && k<count;i++)
            {
                var ch=info.characterInfo[i];
                var slot=slots[k];
                if (ch.index!=slot.sourceIndex) continue;
                slot.glyph.rectTransform.localPosition=new Vector3((ch.origin+ch.xAdvance)*.5f,(ch.ascender+ch.descender)*.5f,0);
                k++;
            }
        }
        internal bool Describes(HudBinding binding, InputAction firstAction, HudHint hint)
        {
            if (string.IsNullOrEmpty(binding.label)) return false;
            for (int i=0;i<count;i++)
            {
                var s=slots[i];
                var action=binding.action??firstAction;
                if (s.action!=null && s.action==action) return true;
                if (s.action!=null || binding.key!=s.key) continue;
                switch(s.token)
                {
                    case "airlockAction" when UiRoot.Instance.AimedPad: return true;
                    case "cargoLoad" when hint.cargoProgress: return true;
                    case "cargoDispatch" when UiRoot.Instance.AimedCargoDispatch: return true;
                }
            }
            return false;
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool ShowsKey(string name)
        {
            for(int i=0;i<count;i++) if(slots[i].glyph.legend.enabled && slots[i].glyph.legend.text==name) return true;
            return false;
        }
#endif
    }
}
