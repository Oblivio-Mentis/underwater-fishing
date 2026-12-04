using System.Collections.Generic;
using TMPro;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Raid.UI
{
    // One set of bound controls. Only their geometry and typography change between presentations.
    internal sealed class InGameSettingsLayout
    {
        static readonly ProfilerMarker PaintMarker = new("IGUI04.SettingsPresentation");
        internal const float Width = 812, Height = 826;
        readonly SettingsPage page;
        readonly List<(RectTransform rect, Box menu, Box game)> boxes = new();
        readonly List<(TMP_Text label, TypeStyle menu, TypeStyle game)> labels = new();
        readonly List<GameObject> decoration = new();
        readonly List<(Transform handle,Vector3 original)> handles = new();
        readonly List<(Selectable control,ColorBlock menu)> controls = new();
        readonly Image backFrame, applyFrame;
        readonly Sprite rowFrame, rail;
        readonly string originalHeading;
        readonly CanvasGroup entrance;
        bool active;

        readonly struct Box
        {
            readonly Vector2 min, max, pivot, position, size;
            internal Box(RectTransform r)
            {
                min=r.anchorMin; max=r.anchorMax; pivot=r.pivot; position=r.anchoredPosition; size=r.sizeDelta;
            }
            internal Box(float x,float y,float width,float height)
            {
                min=max=pivot=Vector2.up; position=new Vector2(x,-y); size=new Vector2(width,height);
            }
            internal void Apply(RectTransform r)
            {
                r.anchorMin=min; r.anchorMax=max; r.pivot=pivot; r.sizeDelta=size; r.anchoredPosition=position;
            }
        }

        readonly struct TypeStyle
        {
            readonly TMP_FontAsset font;
            readonly float size, spacing;
            readonly TextAlignmentOptions alignment;
            readonly Color color;
            readonly bool auto;
            internal TypeStyle(TMP_Text t)
            {
                font=t.font; size=t.fontSize; spacing=t.characterSpacing; alignment=t.alignment; color=t.color; auto=t.enableAutoSizing;
            }
            internal TypeStyle(TMP_FontAsset font,float size,TextAlignmentOptions alignment,float spacing,float alpha)
            {
                this.font=font; this.size=size; this.alignment=alignment; this.spacing=spacing;
                color=new Color(.97f,.98f,.97f,alpha); auto=false;
            }
            internal void Apply(TMP_Text t)
            {
                t.font=font; t.fontSize=size; t.characterSpacing=spacing; t.alignment=alignment; t.enableAutoSizing=auto; t.color=color;
            }
        }

        void Place(RectTransform r,float x,float y,float w,float h) =>
            boxes.Add((r,new Box(r),new Box(x,y,w,h)));

        void Text(TMP_Text t,float x,float y,float width,float height,float size,
            TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft,float spacing=0,float alpha=1)
        {
            Place(t.rectTransform,x,y,width,height);
            labels.Add((t,new TypeStyle(t),new TypeStyle(UiKit.Font,size,align,spacing,alpha)));
        }

        Image Frame(RectTransform parent,string name,Sprite sprite,float padding)
        {
            var image=UiKit.Panel(parent,name,Color.white);
            UiKit.Fill(image.rectTransform,-padding);
            image.transform.SetAsFirstSibling();
            image.sprite=sprite;
            image.type=Image.Type.Sliced;
            decoration.Add(image.gameObject);
            return image;
        }

        internal InGameSettingsLayout(SettingsPage settings)
        {
            page=settings;
            var panel=Resources.Load<Sprite>("InGameSettings/Panel");
            rowFrame=Resources.Load<Sprite>("InGameSettings/Row");
            var action=Resources.Load<Sprite>("InGameSettings/Action");
            rail=Resources.Load<Sprite>("InGameSettings/Rail");
            originalHeading=page.heading.text;
            menuSize=page.form.sizeDelta;
            entrance=page.form.gameObject.AddComponent<CanvasGroup>();
            Frame(page.form,"Panel outline",panel,24);
            Text(page.heading,24,1,Width-48,74,55,TextAlignmentOptions.Midline);
            Place(page.scroll.viewport,46,80,720,639);
            Place(page.scroll.content,0,0,720,1068);

            string[] groups={UiText.PictureGroup,UiText.SoundGroup,UiText.CameraGroup,UiText.ExtraGroup};
            float[] groupY={0,304,496,708};
            for(int i=0;i<groups.Length;i++)
                Section(page.scroll.content.Find(groups[i]).GetComponent<TMP_Text>(),groupY[i]);

            float[] rowY={42,92,142,242,343,390,437,537,584,631,752,800,848,896,944,192};
            for(int i=0;i<page.rows.Length;i++)
                Row(page.rows[i],rowY[i],i==12?20:23);
            page.StyleVoice(this);

            Text(page.reset.GetComponent<TMP_Text>(),25,1007,670,44,23);
            backFrame=Action(page.back,72,314,action);
            applyFrame=Action(page.apply,427,314,action);
            foreach(var go in decoration)go.SetActive(false);
        }

        internal void Section(TMP_Text label,float y=0)
        {
            Text(label,16,y,690,34,21,TextAlignmentOptions.MidlineLeft,9,.94f);
            var rule=UiKit.Panel(label.transform,"Section rule",new Color(.84f,.90f,.90f,.46f));
            var style=labels[labels.Count-1];
            style.game.Apply(label);
            var left=label.GetPreferredValues(label.text,1000,60).x+29;
            style.menu.Apply(label);
            new Box(left,17,688-left,1.3f).Apply(rule.rectTransform);
            decoration.Add(rule.gameObject);
        }

        internal void Note(TMP_Text label,float size=20)
        {
            Text(label,23,0,674,43,size,TextAlignmentOptions.MidlineLeft,0,.84f);
        }

        internal void Row(UiSettingRowView row,float y=0,float captionSize=23,TMP_Text mute=null)
        {
            var parent=(RectTransform)row.transform;
            Place(parent,12,y,696,43);
            Frame(parent,"Row outline",rowFrame,4);
            Text(row.caption,30,0,mute?210:338,43,captionSize);
            if(row.slider)
            {
                if(mute)
                {
                    Text(mute,247,0,134,43,20,TextAlignmentOptions.Midline);
                    var button=mute.GetComponent<Button>();
                    controls.Add((button,button.colors));
                }
                Place((RectTransform)row.slider.transform,mute?386:329,0,mute?225:282,43);
                Text(row.value,608,0,76,43,23,TextAlignmentOptions.MidlineRight);
                var track=UiKit.Panel(row.slider.fillRect.parent,"Quiet track",new Color(.47f,.59f,.58f,.33f));
                track.transform.SetAsFirstSibling();
                var bar=UiKit.Panel(row.slider.fillRect,"Illuminated fill",Color.white);
                foreach(var line in new[]{track,bar})
                {
                    line.rectTransform.anchorMin=new Vector2(0,.5f);
                    line.rectTransform.anchorMax=new Vector2(1,.5f);
                    line.rectTransform.anchoredPosition=Vector2.zero;
                    line.rectTransform.sizeDelta=line==bar?new Vector2(16,32):new Vector2(0,5);
                    decoration.Add(line.gameObject);
                }
                bar.sprite=rail;bar.type=Image.Type.Sliced;
                handles.Add((row.slider.handleRect,row.slider.handleRect.localScale));
                controls.Add((row.slider,row.slider.colors));
            }
            else if(row.value.TryGetComponent<Button>(out var action))
            {
                Text(row.value,373,0,311,43,23,TextAlignmentOptions.Midline);
                controls.Add((action,action.colors));
            }
            else
            {
                Place((RectTransform)row.previous.transform,391,0,54,43);
                Place((RectTransform)row.next.transform,646,0,49,43);
                Text(row.value,444,0,199,43,23,TextAlignmentOptions.Midline);
                controls.Add((row.previous,row.previous.colors));
                controls.Add((row.next,row.next.colors));
            }
        }

        Image Action(MainMenuChoice choice,float x,float width,Sprite sprite)
        {
            var rect=(RectTransform)choice.transform;
            Place(rect,x,732,width,60);
            Text(choice.caption,7,0,width-14,60,27,TextAlignmentOptions.Midline);
            return Frame(rect,"Action outline",sprite,22);
        }

        internal void Set(bool visible,bool reduced)
        {
            if(active==visible)return;
            active=visible;
            foreach(var box in boxes)(visible?box.game:box.menu).Apply(box.rect);
            foreach(var item in labels)(visible?item.game:item.menu).Apply(item.label);
            foreach(var item in handles)item.handle.localScale=item.original*(visible?1.32f:1);
            foreach(var item in controls)
            {
                var colors=item.menu;
                if(visible)
                {
                    colors.normalColor=new Color(.94f,.95f,.94f);
                    colors.highlightedColor=colors.selectedColor=Color.white;
                    colors.pressedColor=new Color(.91f,.92f,.91f);
                    colors.disabledColor=new Color(.73f,.75f,.73f,.42f);
                }
                item.control.colors=colors;
            }
            foreach(var go in decoration)go.SetActive(visible);
            page.heading.text=visible?"Настройки":originalHeading;
            page.back.halo.enabled=page.apply.halo.enabled=!visible;
            page.form.sizeDelta=visible?new Vector2(Width,Height):menuSize;
            entrance.alpha=visible&&!reduced?0:1;
        }
        readonly Vector2 menuSize;

        internal void Animate(bool reduced)
        {
            if(entrance.alpha<1)entrance.alpha=reduced?1:Mathf.MoveTowards(entrance.alpha,1,Time.unscaledDeltaTime/.14f);
        }

        internal void Paint(float blend,float saved)
        {
            using var sample=PaintMarker.Auto();
            void Tint(MainMenuChoice choice,Image frame)
            {
                bool focused=EventSystem.current && EventSystem.current.currentSelectedGameObject==choice.gameObject;
                float alpha=choice.button.interactable ? (focused?1:.76f) : .48f;
                if(choice==page.apply)alpha=Mathf.Max(alpha,saved*.88f);
                var color=Color.white;
                color.a=Mathf.Lerp(frame.color.a,alpha,blend);
                frame.color=color;
                color.a=choice.button.interactable?.98f:.64f;
                choice.caption.color=color;
            }
            Tint(page.back,backFrame);
            Tint(page.apply,applyFrame);
        }
    }
}
