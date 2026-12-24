using System.Linq;
using UnityEditor;
using UnityEngine;
#if OBS_MA
using nadena.dev.modular_avatar.core;
#endif

namespace OutfitBoneSync.Editor
{
    public static partial class BoneSyncCore
    {
        internal static bool CanEdit(Component c)
            => c != null && !EditorApplication.isPlayingOrWillChangePlaymode &&
               !EditorUtility.IsPersistent(c) && c.gameObject.scene.isLoaded &&
               UnityEditor.SceneManagement.PrefabStageUtility.GetPrefabStage(c.gameObject) == null;

        /// <summary>手動適用のプレビュー。以前の復元用データを再計算の入力にしない。</summary>
        public static SyncPlan PlanOnce(Transform outfit, Transform avatar)
        {
            var invalid = new SyncPlan { outfitRoot = outfit, avatarRoot = avatar };
            if (!CanEdit(outfit) || !CanEdit(avatar))
                return invalid.Stop("再生を停止し、シーン上のアバターと衣装を指定してください。");
            if (outfit == avatar || !outfit.IsChildOf(avatar))
                return invalid.Stop("対象アバター配下の衣装を指定してください。");
            var owner = outfit.GetComponentInParent<VRC.SDKBase.VRC_AvatarDescriptor>(true);
            if (owner != null && owner.transform != avatar)
                return invalid.Stop("別のアバターの衣装は適用できません。");
            var animator = avatar.GetComponent<Animator>();
            var hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (hips != null && hips.IsChildOf(outfit))
                return invalid.Stop("本体の骨格を含むオブジェクトは衣装に指定できません。");
#if OBS_MA
            if (outfit.GetComponentsInChildren<ModularAvatarMergeArmature>(true)
                    .Concat(outfit.GetComponentsInParent<ModularAvatarMergeArmature>(true))
                    .Any(m => m.enabled && m.LockMode == ArmatureLockMode.BidirectionalExact))
                return invalid.Stop("MA Merge Armature が双方向です。素体にも反映されるため、追従設定を確認してください。");
#endif
            var old = outfit.GetComponent<OutfitBoneSync>();
            return Plan(outfit, avatar, old != null ? old.referenceAvatar : null, null);
        }

        /// <summary>直前に検証した計画の差分だけを反映する。記録やコンポーネントは作らない。</summary>
        internal static SyncResult ApplyPlan(SyncPlan plan, bool recordUndo)
        {
            var result = new SyncResult { avatarRoot = plan.avatarRoot, pairCount = plan.pairCount };
            result.warnings.AddRange(plan.warnings);
            if (!plan.CanApply) return result;
            var changed = plan.bones.Where(b => b.Changes).ToArray();
            if (changed.Length > 0)
            {
                const string label = "Outfit Bone Sync 単発適用";
                if (recordUndo)
                {
                    Undo.IncrementCurrentGroup();
                    Undo.SetCurrentGroupName(label);
                    Undo.RecordObjects(changed.Select(b => (Object)b.bone).ToArray(), label);
                }
                foreach (var bp in changed)
                {
                    SetLocal(bp.bone, bp.newPosition, bp.newRotation, bp.newScale);
                    MarkDirty(bp.bone);
                }
            }
            result.applied = true;
            result.changedCount = changed.Length;
            return result;
        }

        public static bool CanDetach(OutfitBoneSync c)
            => CanEdit(c) && (!PrefabUtility.IsPartOfPrefabInstance(c) || PrefabUtility.IsAddedComponentOverride(c));

        /// <summary>現在値を保ったまま、シーンで追加された旧コンポーネントだけを外す。</summary>
        public static bool DetachKeepingPose(OutfitBoneSync c)
        {
            if (!CanDetach(c)) return false;
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Outfit Bone Sync 旧記録を外す");
            Undo.DestroyObjectImmediate(c);
            return true;
        }
    }
}
