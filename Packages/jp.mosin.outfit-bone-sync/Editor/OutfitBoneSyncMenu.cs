using System.Linq;
using UnityEditor;
using UnityEngine;

namespace OutfitBoneSync.Editor
{
    public static class OutfitBoneSyncMenu
    {
        [MenuItem("Tools/ryoctrl/Outfit Bone Sync", false, 0)]
        static void OpenWindow() => OutfitBoneSyncWindow.OpenForSelection();

        [MenuItem("GameObject/Outfit Bone Sync", false, 0)]
        static void OpenWindowFromHierarchy() => OutfitBoneSyncWindow.OpenForSelection();

        /// <summary>選択した衣装の Transform だけを一度更新する。自動追従は登録しない。</summary>
        public static SyncResult FitOnce(GameObject outfit, Transform avatar = null)
        {
            var root = outfit != null ? outfit.transform : null;
            if (root != null && avatar == null)
            {
                var old = root.GetComponent<OutfitBoneSync>();
                avatar = old != null ? BoneSyncCore.FindAvatarRoot(old) : BoneSyncCore.FindAvatarRoot(root);
            }
            return BoneSyncCore.ApplyPlan(BoneSyncCore.PlanOnce(root, avatar), true);
        }

        [System.Obsolete("FitOnce の戻り値の applied を確認してください。Fit は既存コンポーネントがなければ成功時も null を返します。")]
        public static OutfitBoneSync Fit(GameObject outfit)
        {
            var result = FitOnce(outfit);
            Log(outfit, result);
            return result.applied && outfit != null ? outfit.GetComponent<OutfitBoneSync>() : null;
        }

        public static void Report(OutfitBoneSync c, SyncResult r) => Log(c != null ? c.gameObject : null, r);

        static void Log(GameObject outfit, SyncResult r)
        {
            foreach (var w in r.warnings.Distinct()) Debug.LogWarning($"[OutfitBoneSync] {outfit?.name}: {w}", outfit);
            if (r.applied) Debug.Log($"[OutfitBoneSync] {outfit.name}: 単発適用（対応 {r.pairCount}、変更 {r.changedCount}）", outfit);
        }
    }
}
