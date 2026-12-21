using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace StillAwake
{
    public sealed class DesktopView : MonoBehaviour
    {
        static readonly Color Teal = new Color(.46f, .82f, .77f);
        static readonly Color Bar = new Color(.10f, .18f, .20f);
        static readonly Color Active = new Color(.14f, .34f, .34f);
        readonly Stack<(int query, int story)> history = new Stack<(int, int)>();
        readonly Button[] queries = new Button[CityNews.Queries.Length];
        readonly Button[] links = new Button[4];
        int query, story;
        RectTransform list;
        Text address, heading, article;
        Button back, related;
        Image monitor;
        public bool IsOpen => gameObject.activeSelf;
        public event Action Closed;

        static Button Link(string name, Transform parent, string label, UnityEngine.Events.UnityAction action,
            float x, float y, float right, float top, int size = 24)
        {
            Button button = Ui.Button(name, parent, label, action, size, Bar);
            Ui.Anchors((RectTransform)button.transform, x, y, right, top);
            var text = button.GetComponentInChildren<Text>();
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 13;
            text.resizeTextMaxSize = size;
            return button;
        }

        public static DesktopView Create(RectTransform canvas)
        {
            var root = Ui.Image("Computer", canvas, Color.black, raycast: true);
            Ui.Stretch(root.rectTransform);
            var view = root.gameObject.AddComponent<DesktopView>();
            view.monitor = Ui.Image("Monitor", root.transform, Color.white);
            var desk = Ui.Stretch(view.monitor.rectTransform);
            var fit = desk.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = 16f / 9f;
            var screen = Ui.Anchors(Ui.Image("Browser", desk, new Color(.045f,.085f,.10f)).rectTransform,
                .119f, .345f, .881f, .94f);
            var bar = Ui.Anchors(Ui.Image("Toolbar", screen, Bar).rectTransform, 0, .875f, 1, 1);
            view.back = Link("Back", bar, "← Назад", view.Back, .01f, .12f, .12f, .88f);
            Link("Home", bar, "Главная", () => view.Navigate(-1), .125f, .12f, .23f, .88f);
            var url = Ui.Anchors(Ui.Image("Location", bar, Ui.Ink).rectTransform, .25f,.16f,.98f,.84f);
            view.address = Ui.Text("Address", url, "", 22, Teal, TextAnchor.MiddleLeft);
            Ui.Stretch(view.address.rectTransform, 20, 0, 10, 0);

            Ui.Anchors(Ui.Text("Search", screen, "ИСКАТЬ В СЕТИ", 22, Teal, TextAnchor.MiddleLeft,
                FontStyle.Bold).rectTransform, .025f,.72f,.26f,.84f);
            for (int i = 0; i < view.queries.Length; i++)
            {
                int index = i;
                float top = .69f - i * .147f;
                view.queries[i] = Link("Query " + i, screen, CityNews.Queries[i], () => view.Navigate(index),
                    .02f, top - .125f, .26f, top);
            }
            Ui.Anchors(Ui.Image("Divider", screen, Bar).rectTransform, .28f,.04f,.282f,.83f);
            view.heading = Ui.Text("Headline", screen, "", 32, Ui.Paper, TextAnchor.MiddleLeft, FontStyle.Bold);
            Ui.Anchors(view.heading.rectTransform, .31f,.695f,.98f,.86f);
            view.list = Ui.Anchors(Ui.Node("Results", screen), .31f, .055f, .98f, .69f);
            for (int i = 0; i < view.links.Length; i++)
            {
                int index = i;
                float top = 1 - i * .25f;
                var button = Link("Story " + i, view.list, "", () => view.Read(index), 0, top - .22f, 1, top, 26);
                button.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                view.links[i] = button;
            }
            view.article = Ui.Text("Article", screen, "", 27, Ui.Paper, TextAnchor.UpperLeft);
            Ui.Anchors(view.article.rectTransform, .31f, .19f, .97f, .68f);
            view.article.verticalOverflow = VerticalWrapMode.Truncate;
            view.article.resizeTextForBestFit = true;
            view.article.resizeTextMinSize = 14;
            view.article.resizeTextMaxSize = 27;
            view.related = Link("Related", screen, "", view.ReadRelated, .31f,.04f,.97f,.155f);
            Link("Close desktop", desk, "Отойти  [Esc]", view.Close, .39f,.036f,.61f,.114f, 26);
            view.gameObject.SetActive(false);
            return view;
        }

        public void Open()
        {
            transform.SetAsLastSibling();
            monitor.sprite = ArtLibrary.Load("Views/desktop");
            history.Clear();
            Show(-1, -1);
            gameObject.SetActive(true);
        }

        void Navigate(int nextQuery, int nextStory = -1)
        {
            if (query == nextQuery && story == nextStory) return;
            history.Push((query, story));
            Show(nextQuery, nextStory);
        }

        void Read(int index)
        {
            // На главной по одной свежей публикации из каждого раздела.
            if (query < 0) Navigate((index + 1) % queries.Length, 0);
            else Navigate(query, index);
        }

        void ReadRelated() => Navigate(query, CityNews.Results[query][story].Related);

        void Back()
        {
            if (history.Count == 0) return;
            var last = history.Pop();
            Show(last.query, last.story);
        }

        void Show(int section, int index)
        {
            query = section;
            story = index;
            back.interactable = history.Count != 0;
            bool reading = story >= 0;
            list.gameObject.SetActive(!reading);
            article.gameObject.SetActive(reading);
            related.gameObject.SetActive(reading);
            for (int i = 0; i < queries.Length; i++)
            {
                var colors = queries[i].colors;
                colors.normalColor = colors.selectedColor = i == query ? Active : Bar;
                queries[i].colors = colors;
            }
            address.text = "severny.local/" + (query < 0 ? "" : reading
                ? "news/" + (query + 1) + "/" + (story + 1) : "search?q=" + CityNews.Queries[query]);
            if (reading)
            {
                var item = CityNews.Results[query][story];
                heading.text = item.Title;
                article.text = "<color=#7bd2c4>" + item.Date + "    /    " + CityNews.Queries[query] + "</color>\n\n" + item.Text;
                Ui.SetLabel(related, "Читайте также   →   " + CityNews.Results[query][item.Related].Title);
                return;
            }
            heading.text = query < 0 ? "СЕВЕРНЫЙ   /   Вечерняя лента" : "Поиск   /   " + CityNews.Queries[query];
            for (int i = 0; i < links.Length; i++)
            {
                var item = query < 0 ? CityNews.Results[(i + 1) % queries.Length][0] : CityNews.Results[query][i];
                Ui.SetLabel(links[i], "  <color=#7bd2c4>" + item.Date + "</color>     " + item.Title);
            }
        }

        public void Close()
        {
            if (!IsOpen) return;
            gameObject.SetActive(false);
            Closed?.Invoke();
        }
    }
}
