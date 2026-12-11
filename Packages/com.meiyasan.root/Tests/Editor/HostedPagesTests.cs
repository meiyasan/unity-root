using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RootView.EditorTools;
using UnityEditor;
using UnityEngine;

namespace RootView.Tests
{
    /// <summary>
    /// The pages RootView's windows, the Inspector and the Scene view draw are no windows: a window that has no
    /// place in the editor's layout is taken by Unity for a broken one ("Invalid editor window"), and while one
    /// was about, maximizing any view (Shift+Space, a double click on its tab) was undone.
    /// </summary>
    public sealed class HostedPagesTests
    {
        private static readonly FieldInfo Parent = typeof(EditorWindow).GetField("m_Parent", BindingFlags.NonPublic | BindingFlags.Instance);

        private static HostedPage[] AskForEveryPage() => new HostedPage[]
        {
            HostedPages.Instance<EventsWindow>(), HostedPages.Instance<EventBrowserWindow>(), HostedPages.Instance<GeometryWindow>(),
            HostedPages.Instance<FieldWindow>(), HostedPages.Instance<PlotsPage>(),
        };

        [Test]
        public void OnceTheViewersPagesAreAskedForNoWindowOfRootViewIsWithoutAPlace()
        {
            Assert.That(Parent, Is.Not.Null, "Unity's window keeps its place in m_Parent");
            HostedPage[] pages = AskForEveryPage();
            foreach (HostedPage page in pages)
            {
                Assert.That(page, Is.Not.Null);
                Assert.That(typeof(EditorWindow).IsAssignableFrom(page.GetType()), Is.False, page.GetType().Name + ": a page, not a window");
                Assert.That(page.hideFlags & HideFlags.HideAndDontSave, Is.EqualTo(HideFlags.HideAndDontSave), page.GetType().Name + ": hidden, never saved");
            }
            var without = new List<string>();
            foreach (EditorWindow one in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (one == null || one.GetType().Namespace == null || !one.GetType().Namespace.StartsWith("RootView")) continue;
                if (Parent.GetValue(one) == null) without.Add(one.GetType().FullName + " \"" + one.titleContent.text + "\"");
            }
            Assert.That(without, Is.Empty, "windows of RootView with no place in the layout");
        }

        [Test]
        public void EachPageIsOneForTheSessionAndKeepsItsScriptThroughAReload()
        {
            HostedPage[] first = AskForEveryPage(), again = AskForEveryPage();
            for (int i = 0; i < first.Length; i++)
            {
                Assert.That(again[i], Is.SameAs(first[i]), first[i].GetType().Name + ": the same page each time");
                Assert.That(Resources.FindObjectsOfTypeAll(first[i].GetType()).Length, Is.EqualTo(1), first[i].GetType().Name + ": one of its kind");
                // a script reload makes a page anew from its script: its class must be the one of its file's name
                MonoScript script = MonoScript.FromScriptableObject(first[i]);
                Assert.That(script, Is.Not.Null, first[i].GetType().Name + ": in a file of its own name");
                Assert.That(script.GetClass(), Is.EqualTo(first[i].GetType()));
            }
        }
    }
}
