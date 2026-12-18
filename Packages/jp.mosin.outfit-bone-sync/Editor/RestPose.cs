using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace OutfitBoneSync.Editor
{
    public static partial class BoneSyncCore
    {
        // 初回と旧版の明示的な移行時だけ使う。結果は本体ボーンの基準空間で保存する。
        sealed class RestPose
        {
            readonly Transform avatar, outfit;
            readonly ReferencePose reference;
            readonly Dictionary<Transform, Matrix4x4> bodyRest = new Dictionary<Transform, Matrix4x4>();
            readonly Dictionary<Transform, Matrix4x4> clothRest = new Dictionary<Transform, Matrix4x4>();
            readonly HashSet<Transform> matched;
            readonly SkinSources bodySkins, clothSkins;
            readonly Matrix4x4 placement;

            public RestPose(Transform avatar, Transform outfit, ReferencePose reference, List<BonePair> pairs)
            {
                this.avatar = avatar;
                this.outfit = outfit;
                this.reference = reference;
                matched = new HashSet<Transform>(pairs.Select(x => x.outfit));
                bodyRest[avatar] = Matrix4x4.identity;
                bodySkins = new SkinSources(avatar, outfit);
                clothSkins = new SkinSources(outfit, null, matched.Contains(outfit));
                // 衣装ルート自体が Merge Armature なら、その親が配置の基準。
                var anchor = matched.Contains(outfit) ? outfit.parent : outfit;
                placement = InRoot(avatar, anchor);
            }

            public bool TryOffset(BonePair pair, out Matrix4x4 offset, out string source)
            {
                offset = Matrix4x4.identity;
                source = null;
                if (!Body(pair.avatar, out var a) || !Invertible(a))
                {
                    source = "本体の基準姿勢を取得できません";
                    return false;
                }
                if (!Cloth(pair.outfit, out var o, out source) || !Invertible(o))
                {
                    source = "衣装の基準姿勢を取得できません";
                    return false;
                }
                // 現在値との近さで判定しない。基準同士が同一なら単位行列を厳密に保存。
                offset = CloseMatrix(a, o) ? Matrix4x4.identity : a.inverse * o;
                return Invertible(offset);
            }

            bool Body(Transform t, out Matrix4x4 m)
            {
                if (bodyRest.TryGetValue(t, out m)) return true;
                var kind = reference.GetLocal(t, out var p, out var r, out var s);
                if (kind == ReferencePose.Missing)
                {
                    var src = AssetBone(t, avatar);
                    if (src == null)
                    {
                        if (!bodySkins.TryGet(t, out m, out _)) return false;
                        bodyRest[t] = m;
                        return true;
                    }
                    p = src.localPosition; r = src.localRotation; s = src.localScale;
                }
                if (t.parent == null || !Body(t.parent, out var parent)) return false;
                bodyRest[t] = m = parent * Matrix4x4.TRS(p, r, s);
                return true;
            }

            bool Cloth(Transform t, out Matrix4x4 m, out string source)
            {
                source = "Prefab";
                if (clothRest.TryGetValue(t, out m)) return true;
                if (t == outfit && !matched.Contains(t))
                {
                    m = placement;
                    return true;
                }
                var src = AssetBone(t, outfit);
                if (src != null)
                {
                    var parent = placement;
                    if (t == outfit || (t.parent != null && Cloth(t.parent, out parent, out _)))
                    {
                        clothRest[t] = m = parent * Local(src);
                        source = PrefabUtility.GetPrefabAssetType(src) == PrefabAssetType.Model ? "FBX" : "Prefab";
                        return true;
                    }
                }
                if (clothSkins.TryGet(t, out var skin, out source))
                {
                    clothRest[t] = m = placement * skin;
                    return true;
                }
                return false;
            }

            // GetCorrespondingObjectFromOriginalSource だけでは衣装作者の Prefab 側の補正が失われる。
            static Transform AssetBone(Transform t, Transform root)
            {
                var instance = PrefabUtility.GetNearestPrefabInstanceRoot(root.gameObject);
                if (instance != root.gameObject) instance = PrefabUtility.GetNearestPrefabInstanceRoot(t.gameObject);
                if (instance == null) return null;
                // 衣装の Armature を直接選んだ場合は、それを含む衣装 Prefab も利用できる。
                if (!instance.transform.IsChildOf(root) && instance.GetComponent<VRC.SDKBase.VRC_AvatarDescriptor>() != null)
                    return null;
                var path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(instance);
                if (string.IsNullOrEmpty(path)) return null;
                var src = PrefabUtility.GetCorrespondingObjectFromSourceAtPath(t, path);
                if (src == null || t == root) return src;
                if (src.parent == null || t.parent == null) return null;
                return PrefabUtility.GetCorrespondingObjectFromSourceAtPath(t.parent, path) == src.parent ? src : null;
            }
        }

        // 展開済み衣装にも対応。FBX の同じボーンか、レンダラー座標系の逆バインド行列から取得。
        sealed class SkinSources
        {
            readonly Transform root, exclude;
            readonly Dictionary<Transform, Matrix4x4> matrices = new Dictionary<Transform, Matrix4x4>();
            readonly HashSet<Transform> conflicts = new HashSet<Transform>();
            readonly HashSet<Transform> fromModel = new HashSet<Transform>();
            readonly bool rootIsBone;
            bool scanned;

            public SkinSources(Transform root, Transform exclude, bool rootIsBone = false)
            {
                this.root = root;
                this.exclude = exclude;
                this.rootIsBone = rootIsBone;
            }

            public bool TryGet(Transform t, out Matrix4x4 matrix, out string source)
            {
                if (!scanned) Scan();
                source = fromModel.Contains(t) ? "FBX" : "Bind Pose";
                return matrices.TryGetValue(t, out matrix) && !conflicts.Contains(t);
            }

            void Scan()
            {
                scanned = true;
                foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh = skin.sharedMesh;
                    if (mesh == null || (exclude != null && skin.transform.IsChildOf(exclude))) continue;
                    var path = AssetDatabase.GetAssetPath(mesh);
                    Transform model = null;
                    if (!string.IsNullOrEmpty(path) && AssetImporter.GetAtPath(path) is ModelImporter)
                        model = AssetDatabase.LoadAssetAtPath<GameObject>(path)?.transform;
                    var bones = skin.bones;
                    var bind = mesh.bindposes;
                    for (int i = 0; i < bones.Length; ++i)
                    {
                        var t = bones[i];
                        var frame = rootIsBone ? root.parent : root;
                        if (t == null || t == frame || !t.IsChildOf(root)) continue;
                        for (var ancestor = t; ancestor != frame; ancestor = ancestor.parent)
                        {
                            var src = model != null ? model.Find(RelativePath(frame, ancestor)) : null;
                            if (src != null)
                            {
                                Add(ancestor, InRoot(model, src), true);
                                continue;
                            }
                            if (ancestor != t || i >= bind.Length || !Invertible(bind[i])) continue;
                            // 骨格の中にあるレンダラーの現在行列からは中立姿勢を推定しない。
                            if (rootIsBone || (skin.transform != root && skin.transform.parent != root)) continue;
                            Add(t, InRoot(root, skin.transform) * bind[i].inverse, false);
                        }
                    }
                }
            }

            void Add(Transform t, Matrix4x4 value, bool model)
            {
                if (fromModel.Contains(t) && !model) return;
                if (model && fromModel.Add(t))
                {
                    matrices[t] = value;
                    conflicts.Remove(t);
                    return;
                }
                if (matrices.TryGetValue(t, out var prev) && !CloseMatrix(prev, value)) conflicts.Add(t);
                else matrices[t] = value;
            }
        }

        static Matrix4x4 Local(Transform t) => Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);

        // ルートの大きなワールド座標・非一様スケールで精度を落とさない。
        static Matrix4x4 InRoot(Transform root, Transform t)
        {
            var m = Matrix4x4.identity;
            for (var x = t; x != root; x = x.parent)
            {
                if (x == null) return root.worldToLocalMatrix * (t != null ? t.localToWorldMatrix : Matrix4x4.identity);
                m = Local(x) * m;
            }
            return m;
        }

        static bool Invertible(Matrix4x4 m)
        {
            var det = m.determinant;
            return !float.IsNaN(det) && !float.IsInfinity(det) && Mathf.Abs(det) > 1e-12f;
        }

        static bool CloseMatrix(Matrix4x4 a, Matrix4x4 b)
        {
            for (int i = 0; i < 4; i++)
                if ((a.GetColumn(i) - b.GetColumn(i)).sqrMagnitude > (i == 3 ? 1e-10f : 1e-9f)) return false;
            return true;
        }
    }
}
