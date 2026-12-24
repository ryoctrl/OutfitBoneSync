using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace OutfitBoneSync.Editor
{
    /// <summary>
    /// アバターと衣装を選び、適用するとどのボーンがどう変わるかを見てから、一度だけ適用するウィンドウ。
    /// ボタンを押すまでシーンは変えない。
    /// </summary>
    public class OutfitBoneSyncWindow : EditorWindow
    {
        [SerializeField] Transform _avatar;
        [SerializeField] List<Transform> _extra = new List<Transform>();
        [SerializeField] List<Transform> _selected = new List<Transform>();

        class Entry
        {
            public Transform root;
            public SyncPlan plan;
        }

        readonly List<Entry> _entries = new List<Entry>();
        readonly List<Transform> _sceneAvatars = new List<Transform>();
        readonly HashSet<Transform> _collapsed = new HashSet<Transform>();
        List<AvatarBoneChange> _avatarChanges = new List<AvatarBoneChange>();
        bool _dirty = true;
        bool _showAvatarChanges = true;
        Vector2 _scroll;
        string _message;

        public static OutfitBoneSyncWindow Open()
        {
            var w = GetWindow<OutfitBoneSyncWindow>();
            w.minSize = new Vector2(600, 460);
            w.Show();
            return w;
        }

        /// <summary>Hierarchy で選んでいる物から、アバター（と衣装）を入れて開く。</summary>
        public static OutfitBoneSyncWindow OpenForSelection()
        {
            var w = Open();
            var go = Selection.activeGameObject;
            if (go != null && !EditorUtility.IsPersistent(go)) w.SetFromSelection(go.transform);
            return w;
        }

        /// <summary>
        /// アバターから開く場合は衣装を明示的に選択する。
        /// 衣装（またはその中の物）を選んでいれば、その衣装のアバターと、その衣装だけを選ぶ。
        /// </summary>
        public void SetFromSelection(Transform t)
        {
            if (t.GetComponent<VRC.SDKBase.VRC_AvatarDescriptor>() != null)
            {
                SetAvatarAndOutfit(t, null);
                return;
            }
            var avatar = BoneSyncCore.FindAvatarRoot(t);
            if (avatar == null) return;
            var outfit = t;
            while (outfit.parent != null && outfit.parent != avatar) outfit = outfit.parent;
            SetAvatarAndOutfit(avatar, BoneSyncCore.FindOutfitCandidates(avatar).Contains(outfit) ? outfit : null);
        }

        public void SetAvatarAndOutfit(Transform avatar, Transform outfit)
        {
            SetAvatar(avatar);
            _selected.Clear();
            _message = null;
            _dirty = true;
            if (outfit == null) return;
            _selected.Add(outfit);
            if (!_extra.Contains(outfit) && !BoneSyncCore.FindOutfitCandidates(avatar).Contains(outfit)) _extra.Add(outfit);
        }

        public void SetAvatar(Transform avatar)
        {
            if (_avatar == avatar) return;
            _avatar = avatar;
            _extra.Clear();
            _selected.Clear();
            _message = null;
            _dirty = true;
        }

        public void SetSelected(Transform outfit, bool selected)
        {
            _message = null;
            _selected.Remove(outfit);
            if (selected) _selected.Add(outfit);
            _dirty = true;
        }

        void OnEnable()
        {
            // 開いたままのウィンドウも、再読み込みのたびに今のタイトルにする
            titleContent = new GUIContent("Outfit Bone Sync");
            _selected.Clear(); // 旧版ウィンドウの全選択を引き継がない
            Undo.undoRedoPerformed += MarkDirty;
            EditorApplication.hierarchyChanged += MarkDirty;
        }

        void OnDisable()
        {
            Undo.undoRedoPerformed -= MarkDirty;
            EditorApplication.hierarchyChanged -= MarkDirty;
        }

        void MarkDirty()
        {
            _dirty = true;
            Repaint();
        }

        void OnFocus() => MarkDirty();

        bool IsSelected(Entry e) => _selected.Contains(e.root);

        void Refresh()
        {
            _entries.Clear();
            _avatarChanges = new List<AvatarBoneChange>();
            _sceneAvatars.Clear();
            _sceneAvatars.AddRange(FindObjectsByType<VRC.SDKBase.VRC_AvatarDescriptor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(x => !EditorUtility.IsPersistent(x))
                .Select(x => x.transform)
                .OrderBy(x => x.gameObject.scene.name).ThenBy(x => x.GetSiblingIndex()));
            if (_avatar == null) return;

            var outfits = BoneSyncCore.FindOutfitCandidates(_avatar);
            _extra.RemoveAll(x => x == null);
            foreach (var e in _extra)
                if (!outfits.Contains(e)) outfits.Add(e);
            _selected.RemoveAll(x => x == null || !outfits.Contains(x));

            var matched = new HashSet<Transform>();
            foreach (var o in outfits)
            {
                var entry = new Entry { root = o };
                _entries.Add(entry);
                if (!IsSelected(entry)) continue;
                entry.plan = BoneSyncCore.PlanOnce(o, _avatar);
                if (_selected.Any(t => t != o && (o.IsChildOf(t) || t.IsChildOf(o))))
                    entry.plan.Stop("親と子の衣装を同時には適用できません。どちらか一方を選択してください。");
                foreach (var bp in entry.plan.bones)
                    if (bp.avatar != null) matched.Add(bp.avatar);
            }
            _avatarChanges = BoneSyncCore.ListAvatarChanges(_avatar, null, matched);
        }

        void OnGUI()
        {
            if (Event.current.type == EventType.Layout && _dirty)
            {
                Refresh();
                _dirty = false;
            }

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            DrawAvatar();
            if (_avatar != null)
            {
                DrawOutfits();
                DrawPreview();
            }
            EditorGUILayout.EndScrollView();
            if (_avatar != null) DrawFooter();
        }

        static void Header(string text)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField(text, EditorStyles.boldLabel);
        }

        void ShowAvatarMenu(Rect rect)
        {
            var menu = new GenericMenu();
            foreach (var a in _sceneAvatars)
            {
                var avatar = a;
                menu.AddItem(new GUIContent($"{avatar.name}（{avatar.gameObject.scene.name}）"), avatar == _avatar, () =>
                {
                    SetAvatar(avatar);
                    Repaint();
                });
            }
            if (_sceneAvatars.Count == 0) menu.AddDisabledItem(new GUIContent("シーン内にアバターなし"));
            menu.DropDown(rect);
        }

        void DrawAvatar()
        {
            Header("アバター");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var dropped = (GameObject)EditorGUILayout.ObjectField(
                        new GUIContent("アバター", "ドラッグ: アバター、またはその中のオブジェクト（衣装・ボーンなど）"),
                        _avatar != null ? _avatar.gameObject : null, typeof(GameObject), true);
                    if (dropped != null && (_avatar == null || dropped != _avatar.gameObject) && !EditorUtility.IsPersistent(dropped))
                    {
                        var root = dropped.GetComponent<VRC.SDKBase.VRC_AvatarDescriptor>() != null
                            ? dropped.transform
                            : BoneSyncCore.FindAvatarRoot(dropped.transform);
                        if (root != null) SetAvatar(root);
                    }
                    if (EditorGUILayout.DropdownButton(new GUIContent("シーンから選択"), FocusType.Keyboard, GUILayout.Width(110)))
                        ShowAvatarMenu(GUILayoutUtility.GetLastRect());
                }

                if (_avatar == null)
                {
                    EditorGUILayout.HelpBox("アバター未指定", MessageType.Info);
                    return;
                }

                _showAvatarChanges = EditorGUILayout.Foldout(_showAvatarChanges,
                    $"変更済みボーン（{_avatarChanges.Count}）", true);
                if (_showAvatarChanges)
                {
                    if (_avatarChanges.Count == 0)
                        EditorGUILayout.LabelField("なし（ルートの Scale は対象外）",
                            EditorStyles.wordWrappedMiniLabel);
                    BoneSyncGUI.DrawAvatarChanges(_avatar, _avatarChanges);
                }
            }
        }

        void DrawOutfits()
        {
            Header("対象衣装");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (_entries.Count == 0)
                    EditorGUILayout.HelpBox("アバター直下に衣装なし。「衣装を追加」で指定。", MessageType.Info);
                foreach (var e in _entries)
                {
                    using (var row = new EditorGUILayout.HorizontalScope())
                    {
                        // Hierarchy で選択中の衣装の行は背景を付ける（Hierarchy 側で選んだときも同じ）
                        if (Event.current.type == EventType.Repaint && Selection.transforms.Contains(e.root))
                            EditorGUI.DrawRect(row.rect, SelectedRowColor);
                        bool sel = IsSelected(e);
                        bool now = EditorGUILayout.Toggle(sel, GUILayout.Width(18));
                        if (now != sel)
                        {
                            SetSelected(e.root, now);
                            GUIUtility.ExitGUI();
                        }
                        BoneSyncGUI.ObjectLabel(e.root, GUILayout.Width(220));
                        GUILayout.Label(Status(e), EditorStyles.miniLabel);
                        if (_extra.Contains(e.root) &&
                            GUILayout.Button(new GUIContent("×", "一覧から削除（シーンは変更しない）"), GUILayout.Width(22)))
                        {
                            _extra.Remove(e.root);
                            _selected.Remove(e.root);
                            _dirty = true;
                            // 行の数が変わるので、このイベントの残りは描かずに描き直す
                            GUIUtility.ExitGUI();
                        }
                    }
                }
                var add = (GameObject)EditorGUILayout.ObjectField("衣装を追加", null, typeof(GameObject), true);
                if (add != null && !EditorUtility.IsPersistent(add) && !_entries.Any(x => x.root == add.transform))
                {
                    _extra.Add(add.transform);
                    SetSelected(add.transform, true);
                    GUIUtility.ExitGUI();
                }
            }
        }

        static readonly Color SelectedRowColor = new Color(0.24f, 0.48f, 0.9f, 0.3f);

        static string Status(Entry e)
        {
            if (e.plan == null) return "";
            if (!e.plan.CanApply) return "適用保留（変更内容を確認）";
            return e.plan.ChangeCount == 0 ? "変更なし" : $"変更予定 {e.plan.ChangeCount} 本";
        }

        void DrawPreview()
        {
            Header("変更内容");
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(
                    "「選択した衣装に一度だけ適用」を押したときだけ、衣装ボーンの Position / Rotation / Scale を上書きします。" +
                    "適用後は手で調整できます。再適用すると手調整も上書きされます。取り消しは衣装ごとに Ctrl+Z。",
                    EditorStyles.wordWrappedMiniLabel);
                var selected = _entries.Where(IsSelected).ToList();
                if (selected.Count == 0)
                    EditorGUILayout.HelpBox("合わせたい衣装だけにチェックを入れてください。", MessageType.Info);
                foreach (var e in selected)
                {
                    EditorGUILayout.Space(4);
                    if (e.plan == null) continue;
                    int n = e.plan.ChangeCount;
                    string title = !e.plan.CanApply ? "適用保留" : n > 0 ? $"変更 {n} 本" : "変更なし";
                    bool open = !_collapsed.Contains(e.root);
                    bool nowOpen;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        nowOpen = GUILayout.Toggle(open, GUIContent.none, EditorStyles.foldout, GUILayout.Width(14));
                        BoneSyncGUI.ObjectLabel(e.root, GUILayout.Width(220));
                        GUILayout.Label(title, EditorStyles.boldLabel);
                    }
                    if (nowOpen != open)
                    {
                        if (nowOpen) _collapsed.Remove(e.root);
                        else _collapsed.Add(e.root);
                    }
                    if (!nowOpen) continue;
                    if (e.plan.CanApply)
                        EditorGUILayout.LabelField("衣装の基準姿勢", e.plan.source);
                    foreach (var w in e.plan.warnings) EditorGUILayout.HelpBox(w, MessageType.Warning);
                    using (new EditorGUI.IndentLevelScope())
                        BoneSyncGUI.DrawPlanTable(e.plan);
                }
            }
        }

        void DrawFooter()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (GUILayout.Button("プレビューを更新"))
                    MarkDirty();
                int count = _entries.Count(e => IsSelected(e) && e.plan != null && e.plan.CanApply && e.plan.ChangeCount > 0);
                using (new EditorGUI.DisabledScope(count == 0 || _dirty || EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    if (GUILayout.Button($"選択した衣装に一度だけ適用（{count}）", GUILayout.Height(30)))
                    {
                        ApplySelected();
                        GUIUtility.ExitGUI();
                    }
                }
                if (!string.IsNullOrEmpty(_message))
                    EditorGUILayout.HelpBox(_message, MessageType.Info);
            }
        }

        /// <summary>チェックした衣装に適用する（衣装ごとに 1 回の Ctrl+Z で取り消せる）。</summary>
        public List<string> ApplySelected()
        {
            // 見えていた差分と、クリック時点の差分が違う場合は、まず最新の表を見せる。
            var shown = _entries.Where(e => e.root != null && IsSelected(e) && e.plan != null)
                .ToDictionary(e => e.root, e => e.plan);
            Refresh();
            var messages = new List<string>();
            foreach (var e in _entries.Where(IsSelected).ToList())
            {
                if (!e.plan.CanApply)
                {
                    messages.Add($"{e.root.name}: 適用保留。{string.Join(" / ", e.plan.warnings)}");
                    continue;
                }
                if (shown.TryGetValue(e.root, out var previous) && !SamePreview(previous, e.plan))
                {
                    messages.Add($"{e.root.name}: 値が変わったため保留しました。更新後のプレビューを確認してください。");
                    continue;
                }
                var r = BoneSyncCore.ApplyPlan(e.plan, true);
                messages.Add($"{e.root.name}: 変更 {r.changedCount} 本");
            }
            _message = messages.Count > 0 ? string.Join("\n", messages) : null;
            _dirty = true;
            Repaint();
            return messages;
        }

        static bool SamePreview(SyncPlan a, SyncPlan b)
        {
            if (a.avatarRoot != b.avatarRoot || a.bones.Count != b.bones.Count) return false;
            for (int i = 0; i < a.bones.Count; i++)
            {
                var x = a.bones[i];
                var y = b.bones[i];
                if (x.bone != y.bone || x.avatar != y.avatar ||
                    !x.curPosition.Equals(y.curPosition) || !x.curRotation.Equals(y.curRotation) || !x.curScale.Equals(y.curScale) ||
                    !x.newPosition.Equals(y.newPosition) || !x.newRotation.Equals(y.newRotation) || !x.newScale.Equals(y.newScale))
                    return false;
            }
            return true;
        }

        [System.Obsolete("単発適用は Unity の Undo で取り消してください。旧記録の復元は個別の Inspector から行えます。")]
        public List<string> RevertSelected()
            => new List<string> { "単発適用は Ctrl+Z で取り消してください。旧記録の一括復元は行いません。" };
    }
}
