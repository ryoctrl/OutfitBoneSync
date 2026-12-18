using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace OutfitBoneSync.Editor
{
    public static partial class BoneSyncCore
    {
        static SyncPlan MakePlan(Transform outfitRoot, Transform avatarRoot, GameObject referenceAvatar,
            List<OutfitBoneSync.BoneRecord> records, bool savedOnly)
        {
            var plan = new SyncPlan { avatarRoot = avatarRoot, outfitRoot = outfitRoot };
            if (avatarRoot == null || outfitRoot == null || avatarRoot.IsChildOf(outfitRoot))
                return plan.Stop("対象アバターと衣装の指定を確認してください。");
            var pairs = Match(outfitRoot, avatarRoot, plan.warnings);
            plan.pairCount = pairs.Count;
            if (pairs.Count == 0 || plan.warnings.Count != 0)
                return plan.Stop("ボーンの対応を確定できないため適用しません。");

            var known = new Dictionary<Transform, OutfitBoneSync.BoneRecord>();
            if (records != null)
            {
                foreach (var r in records)
                {
                    if (r == null || r.bone == null) continue;
                    if (r.version != 0 && r.version != 1) return plan.Stop("未対応の記録形式です。");
                    if (r.version == 1) known[r.bone] = r;
                    else plan.migrating = true;
                }
            }

            ReferencePose reference = null;
            RestPose rest = null;
            var map = new Dictionary<Transform, BonePlan>();
            foreach (var pair in pairs)
            {
                var t = pair.outfit;
                var a = pair.avatar;
                if (a.IsChildOf(outfitRoot) || !t.IsChildOf(outfitRoot))
                    return plan.Stop($"{t.name}: 対応先が衣装内です。");
                known.TryGetValue(t, out var saved);
                var bp = new BonePlan
                {
                    bone = t, avatar = a, curPosition = t.localPosition, curRotation = t.localRotation, curScale = t.localScale,
                    origPosition = saved?.localPosition ?? t.localPosition,
                    origRotation = saved?.localRotation ?? t.localRotation,
                    origScale = saved?.localScale ?? t.localScale,
                    binding = saved,
                };
                if (saved == null || saved.avatarBone != a || saved.reference != referenceAvatar)
                {
                    if (savedOnly) return plan.Stop($"{t.name}: 対応先が変わりました。編集画面で再適用してください。");
                    reference ??= new ReferencePose(avatarRoot, referenceAvatar);
                    rest ??= new RestPose(avatarRoot, outfitRoot, reference, pairs);
                    if (!rest.TryOffset(pair, out var offset, out var source))
                        return plan.Stop($"{t.name}: {source}。元の Prefab・FBX とボーンの対応を確認してください。");
                    bp.newRecord = true;
                    bp.binding = new OutfitBoneSync.BoneRecord
                    {
                        version = 1, bone = t, avatarBone = a, reference = referenceAvatar,
                        restOffset = offset, source = source,
                        localPosition = bp.origPosition, localRotation = bp.origRotation, localScale = bp.origScale,
                    };
                }
                map.Add(t, bp);
            }

            // 対応から外れたボーンも管理下にある間だけ、復元用の控えを使って戻す。
            foreach (var rec in known.Values)
            {
                if (map.ContainsKey(rec.bone) || !rec.bone.IsChildOf(outfitRoot)) continue;
                if (savedOnly) return plan.Stop($"{rec.bone.name}: 対応が変わりました。編集画面で再適用してください。");
                map.Add(rec.bone, new BonePlan
                {
                    bone = rec.bone, binding = rec,
                    origPosition = rec.localPosition, origRotation = rec.localRotation, origScale = rec.localScale,
                    curPosition = rec.bone.localPosition, curRotation = rec.bone.localRotation, curScale = rec.bone.localScale,
                });
            }
            plan.referenceDescription = reference?.Description ?? "保存済みの基準姿勢";
            plan.source = string.Join(" / ", map.Values.Where(x => x.avatar != null).Select(x => x.binding.source).Distinct());
            var ctx = new PlanContext(avatarRoot);
            foreach (var bp in map.Values.OrderBy(x => Depth(x.bone)))
            {
                if (!ctx.Calculate(bp))
                    return plan.Stop($"{bp.bone.name}: 0 倍などの無効な変換があるため適用しません。");
                plan.bones.Add(bp);
            }
            return plan;
        }

        // 保存した R⁻¹O に本体の現在の C を掛ける。親にも同じ倍率を二重に掛けない。
        sealed class PlanContext
        {
            readonly Transform root;
            readonly Dictionary<Transform, Matrix4x4> placed = new Dictionary<Transform, Matrix4x4>();

            public PlanContext(Transform avatarRoot)
            {
                root = avatarRoot;
                placed[root] = Matrix4x4.identity;
            }

            Matrix4x4 Parent(Transform t)
            {
                if (t == null) return root.worldToLocalMatrix;
                if (placed.TryGetValue(t, out var m)) return m;
                return placed[t] = Parent(t.parent) * Local(t);
            }

            public bool Calculate(BonePlan bp)
            {
                var parent = Parent(bp.bone.parent);
                var a = bp.avatar;
                if (a == null)
                {
                    bp.newPosition = bp.origPosition; bp.newRotation = bp.origRotation; bp.newScale = bp.origScale;
                }
                else
                {
                    var offset = bp.binding.restOffset;
                    var bodyParent = InRoot(root, a.parent);
                    if (!Invertible(parent) || !Invertible(offset)) return false;
                    // 同じ基準姿勢・同じ親座標なら C のローカル値そのものが厳密解。
                    if (offset.Equals(Matrix4x4.identity) && CloseMatrix(parent, bodyParent))
                    {
                        bp.newPosition = a.localPosition; bp.newRotation = a.localRotation; bp.newScale = a.localScale;
                    }
                    else
                    {
                        var target = parent.inverse * InRoot(root, a) * offset;
                        if (!Invertible(target)) return false;
                        Decompose(target, out bp.newPosition, out bp.newRotation, out bp.newScale);
                    }
                }
                // 表示上同じ回転を再代入すると、Unity の再正規化で復元値に丸め誤差が残る。
                var oldQ = new Vector4(bp.curRotation.x, bp.curRotation.y, bp.curRotation.z, bp.curRotation.w);
                var newQ = new Vector4(bp.newRotation.x, bp.newRotation.y, bp.newRotation.z, bp.newRotation.w);
                if (Mathf.Min((oldQ - newQ).sqrMagnitude, (oldQ + newQ).sqrMagnitude) < 1e-11f)
                    bp.newRotation = bp.curRotation;
                var m = parent * Matrix4x4.TRS(bp.newPosition, bp.newRotation, bp.newScale);
                if (!Invertible(m)) return false;
                placed[bp.bone] = m;
                return true;
            }
        }
    }
}
