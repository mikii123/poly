#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LELWare.Poly.Attributes;
using LELWare.Poly.Core;
using UnityEditor;
using UnityEngine;

namespace LELWare.Poly.Editor
{
    [CustomEditor(typeof(PolyBehaviour), editorForChildClasses: true)]
    [CanEditMultipleObjects]
    public class PolyBehaviourEditor : PolyBaseEditor { }

    [CustomEditor(typeof(PolyObject), editorForChildClasses: true)]
    [CanEditMultipleObjects]
    public class PolyObjectEditor : PolyBaseEditor { }

    public class PolyBaseEditor : UnityEditor.Editor
    {
        private readonly Dictionary<string, object> _instances = new();
        private readonly Dictionary<string, Type>   _types     = new();

        // ── Main draw ─────────────────────────────────────────────────────

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            var targetType = target.GetType();
            var store      = GetStore(target);

            var scriptProp = serializedObject.FindProperty("m_Script");
            if (scriptProp != null)
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.PropertyField(scriptProp);

            string lastHeader = null;
            foreach (var member in GetAllMembers(targetType))
            {
                bool isPoly = member.IsDefined(typeof(PolySerializeAttribute), true);

                // Draw [Header] manually only for [PolySerialize] members — regular fields
                // get their header drawn automatically by EditorGUILayout.PropertyField.
                if (isPoly)
                {
                    var header = member.GetCustomAttribute<HeaderAttribute>();
                    if (header != null && header.header != lastHeader)
                    {
                        lastHeader = header.header;
                        EditorGUILayout.Space(4f);
                        EditorGUILayout.LabelField(header.header, EditorStyles.boldLabel);
                    }
                }

                if (isPoly)
                {
                    if (store != null) DrawPolyField(member, store);
                    continue;
                }

                if (member.IsDefined(typeof(HideInInspector), true)) continue;
                if (!member.IsField) continue; // non-Poly properties have no Unity-serialized backing

                var prop = serializedObject.FindProperty(member.Name);
                if (prop != null) EditorGUILayout.PropertyField(prop, true);
            }

            DrawButtons(targetType);
            serializedObject.ApplyModifiedProperties();
        }

        // ── Buttons ───────────────────────────────────────────────────────

        private void DrawButtons(Type type)
        {
            var methods = GetAllMethods(type)
                .Where(m => m.IsDefined(typeof(ButtonAttribute)) && m.GetParameters().Length == 0)
                .ToArray();
            if (methods.Length == 0) return;

            EditorGUILayout.Space(4f);
            EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false, 1f), new Color(0.35f, 0.35f, 0.35f));
            EditorGUILayout.Space(2f);

            foreach (var m in methods)
            {
                var    attr = m.GetCustomAttribute<ButtonAttribute>();
                string lbl  = attr.Label ?? ObjectNames.NicifyVariableName(m.Name);
                float  h    = (float)attr.Size;

                if (GUILayout.Button(lbl, GUILayout.Height(h)))
                {
                    foreach (var t in targets)
                    {
                        Undo.RecordObject(t, lbl);
                        m.Invoke(t, null);
                        EditorUtility.SetDirty(t);
                    }
                    // Clear cache so inspector reads fresh field values immediately
                    _instances.Clear();
                    _types.Clear();
                    serializedObject.ApplyModifiedProperties();
                    serializedObject.Update();
                    Repaint();
                }
            }
        }

        private void DrawPolyField(PolyMember member, PolyStore store)
        {
            string memberName   = member.Name;
            string cacheKey     = $"{target.GetInstanceID()}:{memberName}";
            string label        = ObjectNames.NicifyVariableName(memberName);
            Type   declType     = member.ValueType;
            bool   wantsUnity   = WantsUnityObjectPicker(declType);
            bool   isDictionary = PolySerializer.IsPolyDictionary(declType);
            bool   isCollection = !isDictionary && PolySerializer.IsPolyCollection(declType);

            store.TryGet(memberName, out var entry);
            var storedRef = store.GetUnityRef(memberName);

            if (!_types.ContainsKey(cacheKey))
            {
                Type resolved = null;
                if (isDictionary)       resolved = (member.GetValue(target) as IDictionary)?.GetType();
                else if (isCollection)  resolved = (member.GetValue(target) as IList)?.GetType();
                else if (storedRef != null) resolved = PolySerializer.ResolveUnityRef(storedRef, declType)?.GetType();
                else if (entry != null && !string.IsNullOrEmpty(entry.TypeName)) resolved = Type.GetType(entry.TypeName);
                _types[cacheKey] = resolved;
            }

            var currentType = _types[cacheKey];
            if (isDictionary)  { currentType = (member.GetValue(target) as IDictionary)?.GetType(); _types[cacheKey] = currentType; }
            if (isCollection)  { currentType = (member.GetValue(target) as IList)?.GetType(); _types[cacheKey] = currentType; }

            if (wantsUnity || isCollection || isDictionary)
                DrawUnityPolyRow(label, store, memberName, cacheKey, declType,
                    ref storedRef, ref currentType, ref entry, member, isCollection, isDictionary);
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PrefixLabel(label);
                    string btnLabel = currentType != null ? TypeRegistry.DisplayName(currentType) : "— select type —";
                    var style = new GUIStyle(EditorStyles.popup) { fontStyle = currentType == null ? FontStyle.Italic : FontStyle.Normal };
                    var dropdownRect = GUILayoutUtility.GetRect(new GUIContent(btnLabel), style, GUILayout.ExpandWidth(true));
                    if (EditorGUI.DropdownButton(dropdownRect, new GUIContent(btnLabel), FocusType.Keyboard, style))
                        ShowTypeMenu(dropdownRect, store, memberName, cacheKey, declType, currentType, storedRef, member, isCollection, isDictionary);
                }
            }

            if (isDictionary || isCollection)
            {
                string foldKey = $"{target.GetInstanceID()}:{memberName}:fold";
                bool expanded = _foldouts.Contains(foldKey);
                if (expanded)
                {
                    EditorGUI.indentLevel++;
                    if (isDictionary) { var dict = member.GetValue(target) as IDictionary; if (dict != null) DrawPolyDictElements(member, store, dict); }
                    else              { var list = member.GetValue(target) as IList;        if (list != null) DrawPolyListElements(member, store, list); }
                    EditorGUI.indentLevel--;
                }
            }
            else if (storedRef == null && currentType != null) DrawValueFields(cacheKey, memberName, currentType, entry, store);

            EditorGUILayout.Space(1f);
        }

        private void DrawUnityPolyRow(string label, PolyStore store, string memberName,
            string cacheKey, Type declType, ref UnityEngine.Object storedRef,
            ref Type currentType, ref PolyEntry entry, PolyMember member,
            bool isCollection = false, bool isDictionary = false)
        {
            string  declName    = TypeRegistry.DisplayName(declType);
            string  displayText;
            Texture icon = null;

            if (storedRef != null)
            {
                displayText = $"{storedRef.name} ({TypeRegistry.DisplayName(storedRef.GetType())})";
                icon        = EditorGUIUtility.ObjectContent(storedRef, storedRef.GetType()).image;
            }
            else if (currentType != null)
                displayText = currentType == declType ? TypeRegistry.DisplayName(currentType) : $"{TypeRegistry.DisplayName(currentType)} ({declName})";
            else
                displayText = $"None ({declName})";

            Rect totalRect = EditorGUILayout.GetControlRect(true);
            Rect fieldRect;

            if (isCollection || isDictionary)
            {
                string foldKey = $"{target.GetInstanceID()}:{memberName}:fold";
                bool expanded = _foldouts.Contains(foldKey);
                Rect labelRect = new Rect(totalRect.x, totalRect.y, EditorGUIUtility.labelWidth, totalRect.height);
                bool newExpanded = EditorGUI.Foldout(labelRect, expanded, label, true);
                if (newExpanded != expanded)
                {
                    if (newExpanded) _foldouts.Add(foldKey); else _foldouts.Remove(foldKey);
                }
                fieldRect = new Rect(totalRect.x + EditorGUIUtility.labelWidth, totalRect.y,
                    totalRect.width - EditorGUIUtility.labelWidth, totalRect.height);
            }
            else
            {
                fieldRect = EditorGUI.PrefixLabel(totalRect, new GUIContent(label));
            }

            int  id           = GUIUtility.GetControlID(FocusType.Passive);
            Rect selectorRect = new Rect(fieldRect.xMax - 18, fieldRect.y, 18, fieldRect.height);

            var  prevColor = GUI.color;
            bool validDrag = IsDragValid(declType);
            if (validDrag && fieldRect.Contains(Event.current.mousePosition))
                GUI.color = new Color(0.6f, 1f, 0.6f);

            if (Event.current.type == EventType.Repaint)
            {
                var content = icon != null ? new GUIContent(" " + displayText, icon) : new GUIContent(" " + displayText);
                EditorStyles.objectField.Draw(fieldRect, content, id, DragAndDrop.activeControlID == id, false);
            }

            GUI.color = prevColor;
            Event evt = Event.current;

            if (evt.type == EventType.MouseDown && fieldRect.Contains(evt.mousePosition))
            {
                if (evt.button == 0)
                {
                    if (selectorRect.Contains(evt.mousePosition) || storedRef == null)
                    {
                        // ● selector or empty field → type menu
                        ShowTypeMenu(fieldRect, store, memberName, cacheKey,
                            declType, currentType, storedRef, member, isCollection, isDictionary);
                    }
                    else
                    {
                        // Click on assigned ref → ping (double-click → select)
                        if (evt.clickCount >= 2)
                            Selection.activeObject = storedRef;
                        else
                            EditorGUIUtility.PingObject(storedRef);
                    }
                    evt.Use();
                }
                else if (evt.button == 1)
                {
                    ShowTypeMenu(fieldRect, store, memberName, cacheKey,
                        declType, currentType, storedRef, member, isCollection, isDictionary);
                    evt.Use();
                }
            }

            // ── Drag & drop ──────────────────────────────────────────────
            if (evt.type == EventType.DragUpdated && fieldRect.Contains(evt.mousePosition))
            {
                DragAndDrop.visualMode = validDrag
                    ? DragAndDropVisualMode.Link
                    : DragAndDropVisualMode.Rejected;
                DragAndDrop.activeControlID = id;
                evt.Use();
            }

            if (evt.type == EventType.DragPerform && fieldRect.Contains(evt.mousePosition))
            {
                DragAndDrop.AcceptDrag();
                var dragObj = DragAndDrop.objectReferences?.FirstOrDefault();
                if (dragObj != null)
                    HandleUnityRefAssignment(dragObj, store, memberName, cacheKey, declType,
                        ref storedRef, ref currentType, ref entry, member);
                evt.Use();
            }

            if (evt.type == EventType.DragExited)
                Repaint();
        }

        private void HandleUnityRefAssignment(UnityEngine.Object obj, PolyStore store,
            string memberName, string cacheKey, Type declType,
            ref UnityEngine.Object storedRef, ref Type currentType, ref PolyEntry entry,
            PolyMember member)
        {
            var resolved = PolySerializer.ResolveUnityRef(obj, declType);
            if (resolved == null)
            {
                Debug.LogWarning($"[{nameof(PolyBaseEditor)}] Object does not implement {declType.Name}.");
                return;
            }

            Undo.RecordObject(target, $"Set {memberName}");
            var refToStore       = resolved as UnityEngine.Object ?? obj;
            store.SetUnityRef(memberName, refToStore);
            store.Remove(memberName);
            currentType          = resolved.GetType();
            _types[cacheKey]     = currentType;
            _instances[cacheKey] = resolved;
            storedRef            = refToStore;
            entry                = null;
            member.SetValue(target, resolved);
            EditorUtility.SetDirty(target);
            serializedObject.ApplyModifiedProperties();
            Repaint();
        }

        private readonly HashSet<string> _foldouts = new();

        private static bool IsPolyType(Type t) => t.IsInterface || t.IsAbstract;

        private void DrawPolyListElements(PolyMember member, PolyStore store, IList list)
        {
            string memberName = member.Name;
            Type   elemType   = PolySerializer.GetPolyListElementType(member.ValueType);
            int    count      = list.Count;
            bool   elemIsPoly = IsPolyType(elemType);

            // ── Add button (always visible, above content) ──
            var addRect = EditorGUI.IndentedRect(
                EditorGUILayout.GetControlRect(false, 20f));
            if (GUI.Button(addRect, $"+ Add ({TypeRegistry.DisplayName(elemType)})"))
            {
                if (elemIsPoly)
                {
                    var impls = TypeRegistry.GetImplementations(elemType)
                        .Where(t => !typeof(UnityEngine.Object).IsAssignableFrom(t))
                        .ToList();

                    if (impls.Count == 0)
                    {
                        MutateList(member, list, l => l.Add(null));
                    }
                    else
                    {
                        var menu = new GenericMenu();
                        menu.AddItem(new GUIContent("(empty)"), false,
                            () => MutateList(member, GetOrCreateList(member), l => l.Add(null)));
                        menu.AddSeparator("");
                        foreach (var t in impls)
                        {
                            var captured = t;
                            menu.AddItem(
                                new GUIContent(TypeRegistry.DisplayName(t), TypeRegistry.FullDisplayName(t)),
                                false,
                                () => MutateList(member, GetOrCreateList(member), l => l.Add(TryCreate(captured))));
                        }
                        menu.DropDown(addRect);
                    }
                }
                else
                {
                    MutateList(member, list, l => l.Add(DefaultVal(elemType)));
                }
            }

            // ── Elements ──
            EditorGUILayout.LabelField($"[{count}] elements", EditorStyles.miniLabel);
            EditorGUI.indentLevel++;
            int removeIdx = -1, moveFrom = -1, moveTo = -1;

            for (int i = 0; i < count; i++)
            {
                object   elemObj  = list[i];
                var      elemRef  = elemObj as UnityEngine.Object;
                Type     curType  = elemObj?.GetType();
                string   cacheKey = $"{target.GetInstanceID()}:{memberName}[{i}]";

                if (elemIsPoly)
                {
                    // Poly element — ObjectField picker
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField($"[{i}]", GUILayout.Width(30));
                        DrawListElemField(member, list, i, elemType, elemRef, curType, cacheKey);
                        using (new EditorGUI.DisabledScope(i == 0))
                            if (GUILayout.Button("▲", EditorStyles.miniButtonLeft, GUILayout.Width(22)))
                                { moveFrom = i; moveTo = i - 1; }
                        using (new EditorGUI.DisabledScope(i == count - 1))
                            if (GUILayout.Button("▼", EditorStyles.miniButtonMid, GUILayout.Width(22)))
                                { moveFrom = i; moveTo = i + 1; }
                        if (GUILayout.Button("✕", EditorStyles.miniButtonRight, GUILayout.Width(22)))
                            removeIdx = i;
                    }

                    // Inline value fields for non-unity elements
                    if (elemRef == null && elemObj != null && curType != null)
                    {
                        EditorGUI.indentLevel++;
                        EditorGUI.BeginChangeCheck();
                        foreach (var f in PolyJson.GetFields(curType))
                            f.SetValue(elemObj, DrawTypedField(
                                ObjectNames.NicifyVariableName(f.Name), f.FieldType, f.GetValue(elemObj)));
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(target, $"Edit {memberName}[{i}]");
                            list[i] = elemObj;
                            EditorUtility.SetDirty(target);
                        }
                        EditorGUI.indentLevel--;
                    }
                }
                else
                {
                    // Native element — direct DrawTypedField
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUI.BeginChangeCheck();
                        var newVal = DrawTypedField($"[{i}]", elemType, elemObj);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(target, $"Edit {memberName}[{i}]");
                            list[i] = newVal;
                            EditorUtility.SetDirty(target);
                        }
                        using (new EditorGUI.DisabledScope(i == 0))
                            if (GUILayout.Button("▲", EditorStyles.miniButtonLeft, GUILayout.Width(22)))
                                { moveFrom = i; moveTo = i - 1; }
                        using (new EditorGUI.DisabledScope(i == count - 1))
                            if (GUILayout.Button("▼", EditorStyles.miniButtonMid, GUILayout.Width(22)))
                                { moveFrom = i; moveTo = i + 1; }
                        if (GUILayout.Button("✕", EditorStyles.miniButtonRight, GUILayout.Width(22)))
                            removeIdx = i;
                    }
                }
            }

            EditorGUI.indentLevel--;

            if (moveFrom >= 0) MutateList(member, list, l => { var t = l[moveFrom]; l[moveFrom] = l[moveTo]; l[moveTo] = t; });
            if (removeIdx >= 0) MutateList(member, list, l => RemoveAt(l, removeIdx));

            EditorGUILayout.Space(2f);
        }

        private void DrawListElemField(PolyMember member, IList list, int index,
            Type elemType, UnityEngine.Object elemRef, Type curType, string cacheKey)
        {
            string declName = TypeRegistry.DisplayName(elemType);

            string  displayText;
            Texture icon = null;
            if (elemRef != null)
            {
                displayText = $"{elemRef.name} ({TypeRegistry.DisplayName(elemRef.GetType())})";
                icon = EditorGUIUtility.ObjectContent(elemRef, elemRef.GetType()).image;
            }
            else if (curType != null)
                displayText = $"{TypeRegistry.DisplayName(curType)} ({declName})";
            else
                displayText = $"None ({declName})";

            Rect fieldRect    = GUILayoutUtility.GetRect(GUIContent.none, EditorStyles.objectField,
                                    GUILayout.ExpandWidth(true),
                                    GUILayout.Height(EditorGUIUtility.singleLineHeight));
            int  id           = GUIUtility.GetControlID(FocusType.Passive);
            Rect selectorRect = new Rect(fieldRect.xMax - 18, fieldRect.y, 18, fieldRect.height);

            bool validDrag = IsDragValid(elemType);
            var  prevColor = GUI.color;
            if (validDrag && fieldRect.Contains(Event.current.mousePosition))
                GUI.color = new Color(0.6f, 1f, 0.6f);

            if (Event.current.type == EventType.Repaint)
            {
                var content = icon != null
                    ? new GUIContent(" " + displayText, icon)
                    : new GUIContent(" " + displayText);
                EditorStyles.objectField.Draw(fieldRect, content, id,
                    DragAndDrop.activeControlID == id, false);
            }
            GUI.color = prevColor;

            Event evt = Event.current;

            if (evt.type == EventType.MouseDown && fieldRect.Contains(evt.mousePosition))
            {
                if (evt.button == 0)
                {
                    bool openMenu = selectorRect.Contains(evt.mousePosition)
                                    || elemRef == null;
                    if (openMenu)
                        ShowListElemTypeMenu(fieldRect, member, list, index, elemType, curType);
                    else
                    {
                        if (evt.clickCount >= 2) Selection.activeObject = elemRef;
                        else                     EditorGUIUtility.PingObject(elemRef);
                    }
                    evt.Use();
                }
                else if (evt.button == 1)
                {
                    ShowListElemTypeMenu(fieldRect, member, list, index, elemType, curType);
                    evt.Use();
                }
            }

            if (evt.type == EventType.DragUpdated && fieldRect.Contains(evt.mousePosition))
            {
                DragAndDrop.visualMode      = validDrag ? DragAndDropVisualMode.Link : DragAndDropVisualMode.Rejected;
                DragAndDrop.activeControlID = id;
                evt.Use();
            }

            if (evt.type == EventType.DragPerform && fieldRect.Contains(evt.mousePosition))
            {
                DragAndDrop.AcceptDrag();
                var dragObj = DragAndDrop.objectReferences?.FirstOrDefault();
                if (dragObj != null)
                {
                    var resolved = PolySerializer.ResolveUnityRef(dragObj, elemType);
                    if (resolved != null)
                        MutateList(member, list, l => l[index] = resolved as UnityEngine.Object ?? dragObj);
                }
                evt.Use();
            }

            if (evt.type == EventType.DragExited) Repaint();
        }

        private void ShowListElemTypeMenu(Rect rect, PolyMember member, IList list,
            int index, Type elemType, Type curType)
        {
            var impls = TypeRegistry.GetImplementations(elemType)
                .Where(t => !typeof(UnityEngine.Object).IsAssignableFrom(t))
                .ToList();

            var menu = new GenericMenu();

            menu.AddItem(new GUIContent("(none)"), list[index] == null, () =>
                MutateList(member, GetOrCreateList(member), l => l[index] = null));

            if (impls.Count > 0) menu.AddSeparator("");

            foreach (var t in impls)
            {
                var  captured = t;
                bool sel      = curType == t && !(list[index] is UnityEngine.Object);
                menu.AddItem(
                    new GUIContent(TypeRegistry.DisplayName(t), TypeRegistry.FullDisplayName(t)),
                    sel,
                    () => MutateList(member, GetOrCreateList(member),
                        l => l[index] = TryCreate(captured)));
            }

            menu.DropDown(rect);
        }

        private void MutateList(PolyMember member, IList list, Action<IList> mutation)
        {
            Undo.RecordObject(target, "Poly List");
            mutation(list);
            member.SetValue(target, list);
            _instances.Clear();
            _types.Clear();
            EditorUtility.SetDirty(target);
            Repaint();
        }

        private IList GetOrCreateList(PolyMember member)
        {
            var list = member.GetValue(target) as IList;
            if (list != null) return list;
            var ft = member.ValueType;
            if (ft.IsInterface || ft.IsAbstract)
                ft = typeof(List<>).MakeGenericType(PolySerializer.GetPolyListElementType(ft));
            list = (IList)Activator.CreateInstance(ft);
            member.SetValue(target, list);
            return list;
        }

        // ── Poly Dictionary ──────────────────────────────────────────────

        private void DrawPolyDictElements(PolyMember member, PolyStore store, IDictionary dict)
        {
            string memberName = member.Name;
            var kv = PolySerializer.GetPolyDictKeyValueTypes(member.ValueType);
            if (kv == null) return;
            Type keyType   = kv.Value.key;
            Type valType   = kv.Value.val;
            bool keyIsPoly = IsPolyType(keyType);
            bool valIsPoly = IsPolyType(valType);

            // ── Add Entry (collapsible) ──
            string addFoldKey = $"{target.GetInstanceID()}:{memberName}:addFold";
            bool   addExpanded = _foldouts.Contains(addFoldKey);
            addExpanded = EditorGUILayout.Foldout(addExpanded, "Add Entry", true);
            if (addExpanded) _foldouts.Add(addFoldKey); else _foldouts.Remove(addFoldKey);

            if (addExpanded)
            {
                string addKeyCK = $"{target.GetInstanceID()}:{memberName}:addKey";
                string addValCK = $"{target.GetInstanceID()}:{memberName}:addVal";
                if (!_instances.TryGetValue(addKeyCK, out var stagedKey)) stagedKey = null;
                if (!_instances.TryGetValue(addValCK, out var stagedVal)) stagedVal = null;

                EditorGUI.indentLevel++;

                // Staged key
                if (keyIsPoly)
                {
                    var stagedKeyRef = stagedKey as UnityEngine.Object;
                    var stagedKeyCur = stagedKey?.GetType();
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField("Key", GUILayout.Width(30));
                        DrawDictStagedField(keyType, stagedKey, stagedKeyRef, stagedKeyCur, addKeyCK);
                    }
                    if (stagedKeyRef == null && stagedKey != null && stagedKeyCur != null)
                    {
                        EditorGUI.indentLevel++;
                        EditorGUI.BeginChangeCheck();
                        foreach (var f in PolyJson.GetFields(stagedKeyCur))
                            f.SetValue(stagedKey, DrawTypedField(
                                ObjectNames.NicifyVariableName(f.Name), f.FieldType, f.GetValue(stagedKey)));
                        if (EditorGUI.EndChangeCheck()) _instances[addKeyCK] = stagedKey;
                        EditorGUI.indentLevel--;
                    }
                }
                else
                {
                    EditorGUI.BeginChangeCheck();
                    stagedKey = DrawTypedField("Key", keyType, stagedKey ?? DefaultVal(keyType));
                    if (EditorGUI.EndChangeCheck()) _instances[addKeyCK] = stagedKey;
                }

                // Staged value
                if (valIsPoly)
                {
                    var stagedValRef = stagedVal as UnityEngine.Object;
                    var stagedValCur = stagedVal?.GetType();
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField("Val", GUILayout.Width(30));
                        DrawDictStagedField(valType, stagedVal, stagedValRef, stagedValCur, addValCK);
                    }
                    if (stagedValRef == null && stagedVal != null && stagedValCur != null)
                    {
                        EditorGUI.indentLevel++;
                        EditorGUI.BeginChangeCheck();
                        foreach (var f in PolyJson.GetFields(stagedValCur))
                            f.SetValue(stagedVal, DrawTypedField(
                                ObjectNames.NicifyVariableName(f.Name), f.FieldType, f.GetValue(stagedVal)));
                        if (EditorGUI.EndChangeCheck()) _instances[addValCK] = stagedVal;
                        EditorGUI.indentLevel--;
                    }
                }
                else
                {
                    EditorGUI.BeginChangeCheck();
                    stagedVal = DrawTypedField("Val", valType, stagedVal ?? DefaultVal(valType));
                    if (EditorGUI.EndChangeCheck()) _instances[addValCK] = stagedVal;
                }

                // Add button
                bool keyExists = stagedKey != null && dict.Contains(stagedKey);
                bool keyEmpty  = keyIsPoly && stagedKey == null;
                using (new EditorGUI.DisabledScope(keyEmpty || keyExists))
                {
                    var addRect = EditorGUI.IndentedRect(EditorGUILayout.GetControlRect(false, 20f));
                    string addLabel = keyExists ? "+ Key already exists" : "+ Add";
                    if (GUI.Button(addRect, addLabel))
                    {
                        var capturedKey = stagedKey;
                        var capturedVal = stagedVal;
                        MutateDict(member, dict, d => d[capturedKey] = capturedVal);
                        _instances.Remove(addKeyCK);
                        _instances.Remove(addValCK);
                    }
                }

                EditorGUI.indentLevel--;
            }

            // ── Entries (table: Key | Value | ✕) ──
            int count = dict.Count;
            EditorGUILayout.LabelField($"[{count}] entries", EditorStyles.miniLabel);
            EditorGUI.indentLevel++;

            const float keyRatio = 0.38f;
            const float btnWidth = 22f;
            const float gap      = 4f;

            var keys = new List<object>();
            foreach (var k in dict.Keys) keys.Add(k);
            int removeIdx = -1;

            for (int i = 0; i < keys.Count; i++)
            {
                object keyObj = keys[i];
                object valObj = dict[keyObj];

                // ── Row: key | value | ✕ ──
                Rect row     = EditorGUI.IndentedRect(EditorGUILayout.GetControlRect(false));
                float usable = row.width - btnWidth - gap;
                Rect keyRect = new Rect(row.x, row.y, usable * keyRatio, row.height);
                Rect valRect = new Rect(keyRect.xMax + gap, row.y, usable * (1f - keyRatio), row.height);
                Rect btnRect = new Rect(valRect.xMax + gap, row.y, btnWidth, row.height);

                // Key (read-only)
                if (keyIsPoly)
                    DrawDictCellField(keyRect, keyType, keyObj, keyObj as UnityEngine.Object, keyObj?.GetType());
                else
                    EditorGUI.LabelField(keyRect, keyObj?.ToString() ?? "null");

                // Value
                if (valIsPoly)
                    DrawDictCellValueField(valRect, member, dict, keyObj, valObj, valType, i);
                else
                {
                    EditorGUI.BeginChangeCheck();
                    var newVal = DrawTypedFieldRect(valRect, valType, valObj ?? DefaultVal(valType));
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(target, "Edit dict value");
                        dict[keyObj] = newVal;
                        EditorUtility.SetDirty(target);
                    }
                }

                if (GUI.Button(btnRect, "✕", EditorStyles.miniButton))
                    removeIdx = i;

                // Inline fields for poly value (editable, aligned to value column)
                if (valIsPoly)
                    DrawDictValInline(member, dict, keyObj, valObj, i, valRect.x, valRect.width);
            }

            EditorGUI.indentLevel--;

            if (removeIdx >= 0)
            {
                var keyToRemove = keys[removeIdx];
                MutateDict(member, dict, d => d.Remove(keyToRemove));
            }

            EditorGUILayout.Space(2f);
        }

        private void ShowDictEntryValueMenu(Rect rect, PolyMember member, IDictionary dict,
            object keyObj, Type valType, Type curType)
        {
            var impls = TypeRegistry.GetImplementations(valType).ToList();
            var menu = new GenericMenu();

            menu.AddItem(new GUIContent("(none)"), dict[keyObj] == null, () =>
                MutateDict(member, dict, d => d[keyObj] = null));

            if (impls.Count > 0) menu.AddSeparator("");

            foreach (var t in impls)
            {
                var  captured = t;
                bool sel      = curType == t && !(dict[keyObj] is UnityEngine.Object);
                menu.AddItem(
                    new GUIContent(TypeRegistry.DisplayName(t), TypeRegistry.FullDisplayName(t)),
                    sel,
                    () =>
                    {
                        if (typeof(UnityEngine.Object).IsAssignableFrom(captured)) return;
                        MutateDict(member, dict, d => d[keyObj] = TryCreate(captured));
                    });
            }

            menu.DropDown(rect);
        }

        private void DrawDictValInline(PolyMember member, IDictionary dict,
            object keyObj, object valObj, int entryIndex, float colX, float colWidth)
        {
            var valRef = valObj as UnityEngine.Object;
            if (valRef != null || valObj == null) return;
            var curType = valObj.GetType();
            var fields  = PolyJson.GetFields(curType);
            if (fields.Length == 0) return;

            const float labelRatio = 0.35f;

            EditorGUI.BeginChangeCheck();
            foreach (var f in fields)
            {
                // Entire inline editor sits inside the value column
                Rect lineRect  = EditorGUILayout.GetControlRect(false);
                float labelW   = colWidth * labelRatio;
                float fieldW   = colWidth - labelW - 2f;
                Rect labelRect = new Rect(colX, lineRect.y, labelW, lineRect.height);
                Rect fieldRect = new Rect(colX + labelW + 2f, lineRect.y, fieldW, lineRect.height);

                EditorGUI.LabelField(labelRect, ObjectNames.NicifyVariableName(f.Name));
                f.SetValue(valObj, DrawTypedFieldRect(fieldRect, f.FieldType, f.GetValue(valObj)));
            }
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(target, "Edit dict value");
                dict[keyObj] = valObj;
                EditorUtility.SetDirty(target);
            }
        }

        // Rect-based ObjectField display for a dict cell (read-only, e.g. keys)
        private void DrawDictCellField(Rect rect, Type elemType, object elemObj,
            UnityEngine.Object elemRef, Type curType)
        {
            string declName = TypeRegistry.DisplayName(elemType);
            string displayText;
            Texture icon = null;

            if (elemRef != null)
            {
                displayText = $"{elemRef.name} ({TypeRegistry.DisplayName(elemRef.GetType())})";
                icon = EditorGUIUtility.ObjectContent(elemRef, elemRef.GetType()).image;
            }
            else if (curType != null)
                displayText = $"{TypeRegistry.DisplayName(curType)} ({declName})";
            else
                displayText = $"None ({declName})";

            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (Event.current.type == EventType.Repaint)
            {
                var content = icon != null
                    ? new GUIContent(" " + displayText, icon)
                    : new GUIContent(" " + displayText);
                EditorStyles.objectField.Draw(rect, content, id, false, false);
            }
        }

        // Rect-based ObjectField for dict value (interactive — type menu + D&D)
        private void DrawDictCellValueField(Rect rect, PolyMember member, IDictionary dict,
            object keyObj, object valObj, Type valType, int entryIndex)
        {
            string  declName = TypeRegistry.DisplayName(valType);
            var     valRef   = valObj as UnityEngine.Object;
            Type    valCur   = valObj?.GetType();
            string  displayText;
            Texture icon = null;

            if (valRef != null)
            {
                displayText = $"{valRef.name} ({TypeRegistry.DisplayName(valRef.GetType())})";
                icon = EditorGUIUtility.ObjectContent(valRef, valRef.GetType()).image;
            }
            else if (valCur != null)
                displayText = $"{TypeRegistry.DisplayName(valCur)} ({declName})";
            else
                displayText = $"None ({declName})";

            int  id           = GUIUtility.GetControlID(FocusType.Passive);
            Rect selectorRect = new Rect(rect.xMax - 18, rect.y, 18, rect.height);

            bool validDrag = IsDragValid(valType);
            var  prevColor = GUI.color;
            if (validDrag && rect.Contains(Event.current.mousePosition))
                GUI.color = new Color(0.6f, 1f, 0.6f);

            if (Event.current.type == EventType.Repaint)
            {
                var content = icon != null
                    ? new GUIContent(" " + displayText, icon)
                    : new GUIContent(" " + displayText);
                EditorStyles.objectField.Draw(rect, content, id,
                    DragAndDrop.activeControlID == id, false);
            }
            GUI.color = prevColor;

            Event evt = Event.current;

            if (evt.type == EventType.MouseDown && rect.Contains(evt.mousePosition))
            {
                if (evt.button == 0 || evt.button == 1)
                {
                    ShowDictEntryValueMenu(rect, member, dict, keyObj, valType, valCur);
                    evt.Use();
                }
            }

            if (evt.type == EventType.DragUpdated && rect.Contains(evt.mousePosition))
            {
                DragAndDrop.visualMode = validDrag ? DragAndDropVisualMode.Link : DragAndDropVisualMode.Rejected;
                DragAndDrop.activeControlID = id;
                evt.Use();
            }
            if (evt.type == EventType.DragPerform && rect.Contains(evt.mousePosition))
            {
                DragAndDrop.AcceptDrag();
                var dragObj = DragAndDrop.objectReferences?.FirstOrDefault();
                if (dragObj != null)
                {
                    var resolved = PolySerializer.ResolveUnityRef(dragObj, valType);
                    if (resolved != null)
                        MutateDict(member, dict, d => d[keyObj] = resolved as UnityEngine.Object ?? dragObj);
                }
                evt.Use();
            }
            if (evt.type == EventType.DragExited) Repaint();
        }

        // Rect-based DrawTypedField for native types in dict cells
        private object DrawTypedFieldRect(Rect rect, Type type, object cur)
        {
            if (type == typeof(int))    return EditorGUI.IntField(rect,    cur is int    i ? i : 0);
            if (type == typeof(long))   return EditorGUI.LongField(rect,   cur is long   l ? l : 0L);
            if (type == typeof(float))  return EditorGUI.FloatField(rect,  cur is float  f ? f : 0f);
            if (type == typeof(double)) return EditorGUI.DoubleField(rect, cur is double d ? d : 0.0);
            if (type == typeof(bool))   return EditorGUI.Toggle(rect,      cur is bool   b && b);
            if (type == typeof(string)) return EditorGUI.TextField(rect,   cur as string ?? "");
            if (type.IsEnum)
            {
                Enum en = cur is Enum ev ? ev : (Enum)Enum.GetValues(type).GetValue(0);
                return EditorGUI.EnumPopup(rect, en);
            }
            if (type == typeof(Vector2))    return EditorGUI.Vector2Field(rect, "", cur is Vector2 v2 ? v2 : default);
            if (type == typeof(Vector3))    return EditorGUI.Vector3Field(rect, "", cur is Vector3 v3 ? v3 : default);
            if (type == typeof(Vector4))    return EditorGUI.Vector4Field(rect, "", cur is Vector4 v4 ? v4 : default);
            if (type == typeof(Color))      return EditorGUI.ColorField(rect,      cur is Color col ? col : Color.white);
            if (type == typeof(Rect))       return EditorGUI.RectField(rect,       cur is Rect r ? r : default);
            if (type == typeof(Bounds))     return EditorGUI.BoundsField(rect,     cur is Bounds bnd ? bnd : default);
            EditorGUI.LabelField(rect, cur?.ToString() ?? "null");
            return cur;
        }

        private void DrawDictStagedField(Type elemType, object elemObj,
            UnityEngine.Object elemRef, Type curType, string cacheKey)
        {
            string  declName    = TypeRegistry.DisplayName(elemType);
            string  displayText;
            Texture icon = null;

            if (elemRef != null)
            {
                displayText = $"{elemRef.name} ({TypeRegistry.DisplayName(elemRef.GetType())})";
                icon = EditorGUIUtility.ObjectContent(elemRef, elemRef.GetType()).image;
            }
            else if (curType != null)
                displayText = $"{TypeRegistry.DisplayName(curType)} ({declName})";
            else
                displayText = $"None ({declName})";

            Rect fieldRect = GUILayoutUtility.GetRect(GUIContent.none, EditorStyles.objectField,
                GUILayout.ExpandWidth(true), GUILayout.Height(EditorGUIUtility.singleLineHeight));
            int  id           = GUIUtility.GetControlID(FocusType.Passive);
            Rect selectorRect = new Rect(fieldRect.xMax - 18, fieldRect.y, 18, fieldRect.height);

            bool validDrag = IsDragValid(elemType);
            var  prevColor = GUI.color;
            if (validDrag && fieldRect.Contains(Event.current.mousePosition))
                GUI.color = new Color(0.6f, 1f, 0.6f);

            if (Event.current.type == EventType.Repaint)
            {
                var content = icon != null
                    ? new GUIContent(" " + displayText, icon)
                    : new GUIContent(" " + displayText);
                EditorStyles.objectField.Draw(fieldRect, content, id,
                    DragAndDrop.activeControlID == id, false);
            }
            GUI.color = prevColor;

            Event evt = Event.current;

            if (evt.type == EventType.MouseDown && fieldRect.Contains(evt.mousePosition))
            {
                if (evt.button == 0 || evt.button == 1)
                {
                    ShowDictStagedTypeMenu(fieldRect, elemType, cacheKey);
                    evt.Use();
                }
            }

            // D&D for staged fields
            if (evt.type == EventType.DragUpdated && fieldRect.Contains(evt.mousePosition))
            {
                DragAndDrop.visualMode = validDrag
                    ? DragAndDropVisualMode.Link : DragAndDropVisualMode.Rejected;
                DragAndDrop.activeControlID = id;
                evt.Use();
            }

            if (evt.type == EventType.DragPerform && fieldRect.Contains(evt.mousePosition))
            {
                DragAndDrop.AcceptDrag();
                var dragObj = DragAndDrop.objectReferences?.FirstOrDefault();
                if (dragObj != null)
                {
                    var resolved = PolySerializer.ResolveUnityRef(dragObj, elemType);
                    if (resolved != null)
                        _instances[cacheKey] = resolved as UnityEngine.Object ?? dragObj;
                }
                evt.Use();
            }

            if (evt.type == EventType.DragExited) Repaint();
        }

        private void ShowDictStagedTypeMenu(Rect rect, Type elemType, string cacheKey)
        {
            var impls = TypeRegistry.GetImplementations(elemType).ToList();
            var menu = new GenericMenu();

            var curObj = _instances.TryGetValue(cacheKey, out var existing) ? existing : null;

            menu.AddItem(new GUIContent("(none)"), curObj == null, () =>
            {
                _instances.Remove(cacheKey);
                Repaint();
            });

            if (impls.Count > 0) menu.AddSeparator("");

            foreach (var t in impls)
            {
                var  captured = t;
                bool sel      = curObj != null && curObj.GetType() == t;
                menu.AddItem(
                    new GUIContent(TypeRegistry.DisplayName(t), TypeRegistry.FullDisplayName(t)),
                    sel,
                    () =>
                    {
                        if (typeof(UnityEngine.Object).IsAssignableFrom(captured)) return;
                        _instances[cacheKey] = TryCreate(captured);
                        Repaint();
                    });
            }

            menu.DropDown(rect);
        }

        private void MutateDict(PolyMember member, IDictionary dict, Action<IDictionary> mutation)
        {
            Undo.RecordObject(target, "Poly Dict");
            mutation(dict);
            member.SetValue(target, dict);
            _instances.Clear();
            _types.Clear();
            EditorUtility.SetDirty(target);
            Repaint();
        }

        private IDictionary GetOrCreateDict(PolyMember member)
        {
            var dict = member.GetValue(target) as IDictionary;
            if (dict != null) return dict;
            var ft = member.ValueType;
            var kv = PolySerializer.GetPolyDictKeyValueTypes(ft);
            if (kv == null) return null;
            if (ft.IsInterface || ft.IsAbstract)
                ft = typeof(Dictionary<,>).MakeGenericType(kv.Value.key, kv.Value.val);
            dict = (IDictionary)Activator.CreateInstance(ft);
            member.SetValue(target, dict);
            return dict;
        }

        private void ShowTypeMenu(Rect rect, PolyStore store, string memberName,
            string cacheKey, Type declType, Type currentType,
            UnityEngine.Object storedRef, PolyMember member,
            bool isCollection = false, bool isDictionary = false)
        {
            var impls = TypeRegistry.GetImplementations(declType)
                .Where(t => (isCollection || isDictionary) || !typeof(UnityEngine.Object).IsAssignableFrom(t))
                .ToList();

            var menu = new GenericMenu();

            menu.AddItem(new GUIContent("(none)"), currentType == null && storedRef == null, () =>
            {
                Undo.RecordObject(target, $"Clear {memberName}");
                if (!isCollection && !isDictionary) { store.Remove(memberName); store.RemoveUnityRef(memberName); }
                member.SetValue(target, null);
                _instances.Remove(cacheKey);
                _types[cacheKey] = null;
                EditorUtility.SetDirty(target);
                serializedObject.ApplyModifiedProperties();
                Repaint();
            });

            if (impls.Count > 0) menu.AddSeparator("");

            foreach (var t in impls)
            {
                var  captured = t;
                bool sel      = t == currentType && storedRef == null;

                menu.AddItem(new GUIContent(TypeRegistry.DisplayName(t), TypeRegistry.FullDisplayName(t)), sel, () =>
                {
                    if (captured == currentType && storedRef == null) return;

                    Undo.RecordObject(target, $"Set {memberName}");
                    if (isDictionary)
                    {
                        member.SetValue(target, (IDictionary)Activator.CreateInstance(captured));
                        _instances.Clear();
                        _types.Clear();
                    }
                    else if (isCollection)
                    {
                        member.SetValue(target, (IList)Activator.CreateInstance(captured));
                        _instances.Clear();
                        _types.Clear();
                    }
                    else
                    {
                        var newInst = TryCreate(captured);
                        store.Set(memberName, captured.AssemblyQualifiedName, PolyJson.Serialize(newInst));
                        store.RemoveUnityRef(memberName);
                        _instances[cacheKey] = newInst;
                        _types[cacheKey]     = captured;
                        member.SetValue(target, newInst);
                    }
                    EditorUtility.SetDirty(target);
                    serializedObject.ApplyModifiedProperties();
                    Repaint();
                });
            }

            menu.DropDown(rect);
        }

        private void DrawValueFields(string cacheKey, string memberName,
            Type currentType, PolyEntry entry, PolyStore store)
        {
            if (!_instances.TryGetValue(cacheKey, out var inst)
                || inst == null || inst.GetType() != currentType)
            {
                inst = DeserializeInstance(entry?.Json, currentType);
                _instances[cacheKey] = inst;
            }

            var fields = PolyJson.GetFields(currentType);
            if (fields.Length == 0) return;

            EditorGUI.indentLevel++;
            EditorGUI.BeginChangeCheck();

            foreach (var f in fields)
                f.SetValue(inst, DrawTypedField(
                    ObjectNames.NicifyVariableName(f.Name), f.FieldType, f.GetValue(inst)));

            if (EditorGUI.EndChangeCheck())
            {
                store.Set(memberName, currentType.AssemblyQualifiedName, PolyJson.Serialize(inst));
                Undo.RecordObject(target, $"Edit {memberName}");
                EditorUtility.SetDirty(target);
                serializedObject.ApplyModifiedProperties();
            }

            EditorGUI.indentLevel--;
        }

        private object DrawTypedField(string label, Type type, object cur)
        {
            if (type == typeof(int))    return EditorGUILayout.IntField(label,    cur is int    i ? i : 0);
            if (type == typeof(long))   return EditorGUILayout.LongField(label,   cur is long   l ? l : 0L);
            if (type == typeof(float))  return EditorGUILayout.FloatField(label,  cur is float  f ? f : 0f);
            if (type == typeof(double)) return EditorGUILayout.DoubleField(label, cur is double d ? d : 0.0);
            if (type == typeof(bool))   return EditorGUILayout.Toggle(label,      cur is bool   b && b);
            if (type == typeof(string)) return EditorGUILayout.TextField(label,   cur as string ?? "");
            if (type == typeof(char))
            {
                string s = EditorGUILayout.TextField(label, cur is char c ? c.ToString() : "");
                return s.Length > 0 ? s[0] : '\0';
            }
            if (type == typeof(Vector2))    return EditorGUILayout.Vector2Field(label, cur is Vector2 v2 ? v2 : default);
            if (type == typeof(Vector3))    return EditorGUILayout.Vector3Field(label, cur is Vector3 v3 ? v3 : default);
            if (type == typeof(Vector4))    return EditorGUILayout.Vector4Field(label, cur is Vector4 v4 ? v4 : default);
            if (type == typeof(Color))      return EditorGUILayout.ColorField(label,   cur is Color col ? col : Color.white);
            if (type == typeof(Color32))    return (Color32)EditorGUILayout.ColorField(label, cur is Color32 c32 ? (Color)c32 : Color.white);
            if (type == typeof(AnimationCurve)) return EditorGUILayout.CurveField(label, cur as AnimationCurve ?? new AnimationCurve());
            if (type == typeof(Rect))       return EditorGUILayout.RectField(label,   cur is Rect r ? r : default);
            if (type == typeof(Bounds))     return EditorGUILayout.BoundsField(label, cur is Bounds bnd ? bnd : default);
            if (type == typeof(Quaternion))
            {
                var euler = cur is Quaternion q ? q.eulerAngles : Vector3.zero;
                return Quaternion.Euler(EditorGUILayout.Vector3Field(label + " (euler)", euler));
            }
            if (type.IsEnum)
            {
                Enum en = cur is Enum ev ? ev : (Enum)Enum.GetValues(type).GetValue(0);
                return EditorGUILayout.EnumPopup(label, en);
            }
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Nullable<>))
                return DrawTypedField(label, type.GetGenericArguments()[0], cur);

            if (IsListOrArray(type))                         return DrawListField(label, type, cur);
            if (typeof(IDictionary).IsAssignableFrom(type)) return DrawDictField(label, type, cur);
            if (IsNestedObject(type))                        return DrawNestedObject(label, type, cur);

            EditorGUILayout.LabelField(label, $"[{type.Name}] — unsupported");
            return cur;
        }

        private object DrawListField(string label, Type listType, object cur)
        {
            Type  elem = listType.IsArray
                ? listType.GetElementType()
                : listType.GetGenericArguments().FirstOrDefault() ?? typeof(object);
            IList list = cur as IList ?? MakeList(listType, elem);

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
                int newCount = Mathf.Max(0, EditorGUILayout.IntField(list.Count, GUILayout.Width(50)));
                if (newCount != list.Count) list = ResizeList(list, elem, listType, newCount);
            }

            EditorGUI.indentLevel++;
            for (int i = 0; i < list.Count; i++)
                list[i] = DrawTypedField($"[{i}]", elem, list[i]);
            EditorGUI.indentLevel--;

            if (!listType.IsArray) return list;
            var arr = Array.CreateInstance(elem, list.Count);
            for (int i = 0; i < list.Count; i++) arr.SetValue(list[i], i);
            return arr;
        }

        private object DrawDictField(string label, Type dictType, object cur)
        {
            var args    = dictType.GetGenericArguments();
            var keyType = args.Length > 0 ? args[0] : typeof(object);
            var valType = args.Length > 1 ? args[1] : typeof(object);
            var dict    = cur as IDictionary ?? (IDictionary)TryCreate(dictType);

            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
            EditorGUI.indentLevel++;

            var  keys   = dict.Keys.Cast<object>().ToList();
            bool broken = false;

            for (int i = 0; i < keys.Count && !broken; i++)
            {
                var val = dict[keys[i]];
                using var h = new EditorGUILayout.HorizontalScope();
                var nk = DrawTypedField("k", keyType, keys[i]);
                var nv = DrawTypedField("v", valType, val);
                if (GUILayout.Button("–", GUILayout.Width(22)))
                    { dict.Remove(keys[i]); broken = true; break; }
                if (!Equals(nk, keys[i]) || !Equals(nv, val))
                    { dict.Remove(keys[i]); try { dict[nk] = nv; } catch { } }
            }

            if (!broken && GUILayout.Button("+ Add"))
            {
                object nk = keyType == typeof(string) ? "" : TryCreate(keyType) ?? DefaultVal(keyType);
                object nv = valType == typeof(string) ? "" : TryCreate(valType) ?? DefaultVal(valType);
                try { dict[nk] = nv; } catch { }
            }

            EditorGUI.indentLevel--;
            return dict;
        }

        private object DrawNestedObject(string label, Type type, object cur)
        {
            if (cur == null) cur = TryCreate(type);
            if (cur == null) { EditorGUILayout.LabelField(label, $"Cannot create {type.Name}"); return null; }
            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
            EditorGUI.indentLevel++;
            foreach (var f in PolyJson.GetFields(type))
                f.SetValue(cur, DrawTypedField(
                    ObjectNames.NicifyVariableName(f.Name), f.FieldType, f.GetValue(cur)));
            EditorGUI.indentLevel--;
            return cur;
        }

        private static void RemoveAt(IList list, int index)
        {
            var items = new List<object>();
            for (int i = 0; i < list.Count; i++)
                if (i != index) items.Add(list[i]);
            list.Clear();
            foreach (var item in items) list.Add(item);
        }

        private static bool IsDragValid(Type declType) =>
            DragAndDrop.objectReferences?.Any(
                o => PolySerializer.ResolveUnityRef(o, declType) != null) == true;

        private static bool WantsUnityObjectPicker(Type t) => t.IsInterface || t.IsAbstract;

        private static PolyStore GetStore(UnityEngine.Object target)
        {
            var f = FindPrivateField(target.GetType(), "_polyStore");
            return f?.GetValue(target) as PolyStore;
        }

        private static FieldInfo FindPrivateField(Type type, string name)
        {
            var t = type;
            while (t != null && t != typeof(object))
            {
                var f = t.GetField(name,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (f != null) return f;
                t = t.BaseType;
            }
            return null;
        }

        private static List<PolyMember> GetAllMembers(Type type)
        {
            var stack  = new Stack<Type>();
            var result = new List<PolyMember>();
            var t = type;
            while (t != null
                && t != typeof(MonoBehaviour) && t != typeof(ScriptableObject)
                && t != typeof(PolyBehaviour)  && t != typeof(PolyObject)
                && t != typeof(object))
            { stack.Push(t); t = t.BaseType; }

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
                                       BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

            foreach (var tt in stack)
            {
                foreach (var f in tt.GetFields(flags))
                    if (!f.IsStatic && (f.IsPublic
                                        || f.IsDefined(typeof(SerializeField))
                                        || f.IsDefined(typeof(PolySerializeAttribute), true)))
                        result.Add(new PolyMember(f));

                // Properties: only those marked [PolySerialize] are surfaced — non-attributed
                // properties have no Unity-serialized backing so the inspector can't draw them.
                foreach (var p in tt.GetProperties(flags))
                {
                    if (!p.IsDefined(typeof(PolySerializeAttribute), true)) continue;
                    if (p.GetIndexParameters().Length > 0) continue;
                    if (!p.CanRead || !p.CanWrite) continue;
                    var getter = p.GetGetMethod(true);
                    if (getter != null && getter.IsStatic) continue;
                    result.Add(new PolyMember(p));
                }
            }
            return result;
        }

        private static IEnumerable<MethodInfo> GetAllMethods(Type type)
        {
            var t = type;
            while (t != null && t != typeof(object))
            {
                foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Public |
                                               BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    yield return m;
                t = t.BaseType;
            }
        }

        private static object DeserializeInstance(string json, Type type)
        {
            if (string.IsNullOrEmpty(json)) return TryCreate(type);
            try { return PolyJson.Deserialize(json, type) ?? TryCreate(type); }
            catch { return TryCreate(type); }
        }

        private static object TryCreate(Type t)
        {
            if (t == null) return null;
            try { return Activator.CreateInstance(t); } catch { return null; }
        }

        private static object DefaultVal(Type t)
        {
            if (t == typeof(string)) return "";
            if (t.IsValueType) try { return Activator.CreateInstance(t); } catch { }
            return null;
        }

        private static bool IsListOrArray(Type t) =>
            t.IsArray || (t.IsGenericType && typeof(IList).IsAssignableFrom(t));

        private static bool IsNestedObject(Type t) =>
            !t.IsPrimitive && t != typeof(string) && !t.IsEnum
            && !IsListOrArray(t) && !typeof(IDictionary).IsAssignableFrom(t)
            && (t.IsClass || (t.IsValueType && !t.IsPrimitive))
            && !typeof(UnityEngine.Object).IsAssignableFrom(t)
            && t != typeof(Vector2) && t != typeof(Vector3) && t != typeof(Vector4)
            && t != typeof(Color)   && t != typeof(Color32) && t != typeof(Quaternion)
            && t != typeof(AnimationCurve) && t != typeof(Rect) && t != typeof(Bounds);

        private static IList MakeList(Type listType, Type elem)
        {
            if (listType.IsArray) return Array.CreateInstance(elem, 0);
            try { return (IList)Activator.CreateInstance(listType); }
            catch { return new List<object>(); }
        }

        private static IList ResizeList(IList list, Type elem, Type listType, int newSize)
        {
            var nl = MakeList(listType, elem);
            if (listType.IsArray)
            {
                var arr = Array.CreateInstance(elem, newSize);
                for (int i = 0; i < Math.Min(list.Count, newSize); i++) arr.SetValue(list[i], i);
                return arr;
            }
            for (int i = 0; i < Math.Min(list.Count, newSize); i++) nl.Add(list[i]);
            while (nl.Count < newSize)
                nl.Add(elem.IsValueType ? Activator.CreateInstance(elem) : null);
            return nl;
        }
    }
}
#endif
