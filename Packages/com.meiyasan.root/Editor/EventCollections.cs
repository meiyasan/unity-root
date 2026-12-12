using System.Collections.Generic;
using RootView.Physics;
using RootView.Rendering;
using UnityEditor;
using UnityEngine;
using Event = RootView.Physics.Event;

namespace RootView.EditorTools
{
    /// <summary>The player bar's menu of the event's collections: <see cref="EventCollections"/> as a <see cref="GenericMenu"/>.</summary>
    public static class CollectionMenu
    {
        /// <summary>
        /// A menu of the collections, grouped by part, each a tick; a part's own line switches the whole part, "only" keeps it
        /// alone. A step of the reconstruction or a repeat of another collection (<see cref="CollectionRoles"/>) is said so, and
        /// off until ticked; "All on" ticks those too, in every event, and "All off" puts them back off at first.
        /// </summary>
        public static GenericMenu Of(Event e, EventFilter filter)
        {
            var menu = new GenericMenu();
            List<EventCollections.Group> groups = EventCollections.Groups(e, filter);
            if (groups.Count == 0)
            {
                menu.AddDisabledItem(new GUIContent("No collections in the event shown"));
                return menu;
            }
            void Changed()
            {
                EventFilter.NotifyChanged();
                SceneView.RepaintAll();
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            }
            menu.AddItem(new GUIContent("All on"), false, () => { EventCollections.AllOn(filter); Changed(); });
            menu.AddItem(new GUIContent("All off"), false, () => { EventCollections.AllOff(filter, groups); Changed(); });
            menu.AddSeparator(string.Empty);
            foreach (EventCollections.Group group in groups)
            {
                string part = group.Title;
                if (group.Entries.Count > 1 || group.Part.Length > 0)
                {
                    EventCollections.Group g = group;
                    menu.AddItem(new GUIContent(part + "/All of " + part), g.AllOn(filter), () => { EventCollections.Set(filter, g, !g.AllOn(filter)); Changed(); });
                    menu.AddItem(new GUIContent(part + "/Only " + part), false, () => { EventCollections.Only(filter, groups, g); Changed(); });
                    menu.AddSeparator(part + "/");
                }
                foreach (EventCollections.Entry entry in group.Entries)
                {
                    string name = entry.Name;
                    bool on = filter.ShowsCollection(name);
                    string role = entry.Role == CollectionRole.Own ? string.Empty : " (" + EventCollections.RoleWords(entry.Role) + ")";
                    menu.AddItem(new GUIContent(part + "/" + name + "   (" + EventCollections.Counted(entry) + ")" + role), on, () => { EventCollections.Set(filter, name, !on); Changed(); });
                }
            }
            return menu;
        }
    }
}
