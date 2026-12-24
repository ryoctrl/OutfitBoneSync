using UnityEditor;
using UnityEngine;

namespace OutfitBoneSync.Editor
{
    [CustomEditor(typeof(OutfitBoneSync))]
    public class OutfitBoneSyncInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var c = (OutfitBoneSync)target;
            EditorGUILayout.HelpBox(
                "旧版の記録です。このまま残しても自動追従やビルド時の再適用は行いません。\n" +
                "位置や大きさは Transform で調整できます。再び合わせるときだけウィンドウを開いてください。",
                MessageType.Info);
            using (new EditorGUI.DisabledScope(!BoneSyncCore.CanEdit(c)))
            {
                serializedObject.Update();
                EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(OutfitBoneSync.avatarRoot)),
                    new GUIContent("アバター（手動指定）"));
                if (c.referenceAvatar != null)
                    EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(OutfitBoneSync.referenceAvatar)),
                        new GUIContent("基準アバター"));
                serializedObject.ApplyModifiedProperties();
                var root = BoneSyncCore.FindAvatarRoot(c);
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ObjectField("対象アバター", root, typeof(Transform), true);
                using (new EditorGUI.DisabledScope(root == null))
                {
                    if (GUILayout.Button("単発適用のプレビューを開く"))
                    {
                        OutfitBoneSyncWindow.Open().SetAvatarAndOutfit(root, c.transform);
                        GUIUtility.ExitGUI();
                    }
                }
                EditorGUILayout.Space();
                EditorGUILayout.LabelField($"旧版の復元記録（{c.records.Count} 本）", EditorStyles.boldLabel);
                using (new EditorGUI.DisabledScope(!BoneSyncCore.CanDetach(c)))
                {
                    if (GUILayout.Button("現在の姿勢を保って旧コンポーネントを外す") &&
                        EditorUtility.DisplayDialog("旧コンポーネントを外す",
                            $"{c.name} の Transform は変更しません。旧版の設定と復元記録は削除されます。", "外す", "キャンセル"))
                    {
                        BoneSyncCore.DetachKeepingPose(c);
                        GUIUtility.ExitGUI();
                    }
                }
                if (BoneSyncCore.CanEdit(c) && !BoneSyncCore.CanDetach(c))
                    EditorGUILayout.HelpBox("Prefab 由来のコンポーネントはここでは外せません。", MessageType.Info);
                if (c.records.Count == 0) return;
                if (GUILayout.Button("旧版の記録からボーンを復元…") &&
                    EditorUtility.DisplayDialog("旧版の姿勢に戻す",
                        $"{c.name} の手調整を旧記録で上書きします。直前の単発適用を取り消す場合は Ctrl+Z を使ってください。",
                        "旧記録に戻す", "キャンセル"))
                {
                    BoneSyncCore.RevertAndRemove(c);
                    GUIUtility.ExitGUI();
                }
            }
        }
    }
}
