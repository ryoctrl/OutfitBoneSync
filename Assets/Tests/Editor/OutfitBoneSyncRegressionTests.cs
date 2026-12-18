using NUnit.Framework;
using UnityEngine;

namespace Mosin.Tests
{
    public sealed class OutfitBoneSyncRegressionTests
    {
        // ネイル固有のデータや購入アセットは不要。親子2本の Bind Pose を持つ衣装で実行する。
        [TestCase(false, 1f, true, TestName = "PartialAdjustment")]
        [TestCase(true, 1f, true, TestName = "MigrateDoubleScaleAndRestoreLegacy")]
        [TestCase(false, 1.1f, true, TestName = "RetainAuthoredScale")]
        [TestCase(true, 1f, false, TestName = "NoSourceLeavesLegacyUntouched")]
        public void ApplyAndRestore(bool legacy, float authored, bool withSource)
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            var meshes = new System.Collections.Generic.List<Mesh>();
            try
            {
                System.Action<bool, string> check = (ok, msg) => { if (!ok) throw new System.InvalidOperationException(msg); };
                System.Func<Transform, string, Transform> child = (parent, name) =>
                {
                    var obj = new GameObject(name);
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(obj, scene);
                    obj.transform.SetParent(parent, false);
                    return obj.transform;
                };
                System.Action<Transform, Transform, Transform> bind = (parent, arm, tip) =>
                {
                    var skin = child(parent, "Mesh").gameObject.AddComponent<SkinnedMeshRenderer>();
                    var mesh = new Mesh();
                    meshes.Add(mesh);
                    mesh.vertices = new[] { Vector3.zero, Vector3.up, Vector3.right };
                    mesh.triangles = new[] { 0, 1, 2 };
                    var w = new BoneWeight { boneIndex0 = 1, weight0 = 1f };
                    mesh.boneWeights = new[] { new BoneWeight { boneIndex0 = 0, weight0 = 1f }, w, w };
                    mesh.bindposes = new[] { arm.worldToLocalMatrix * skin.transform.localToWorldMatrix,
                        tip.worldToLocalMatrix * skin.transform.localToWorldMatrix };
                    skin.bones = new[] { arm, tip };
                    skin.rootBone = arm;
                    skin.sharedMesh = mesh;
                };

                var root = child(null, "Avatar");
                root.gameObject.SetActive(false);
                root.gameObject.AddComponent<nadena.dev.ndmf.runtime.components.NDMFAvatarRoot>();
                var body = child(root, "Rig");
                var target = child(body, "Finger");
                target.localPosition = new Vector3(.02f, .01f, 0);
                bind(root, body, target);
                target.localScale = new Vector3(1.23f, 1.3f, 1.23f);
                target.localPosition = new Vector3(.03f, .018f, .002f);
                var outfit = child(root, "Outfit");
                var armature = child(outfit, "Armature.1");
                var finger = child(armature, "Finger");
                finger.localPosition = new Vector3(.02f, .01f, 0);
                finger.localScale = new Vector3(authored, 1, 1);
                if (withSource) bind(outfit, armature, finger);
                var ma = armature.gameObject.AddComponent<nadena.dev.modular_avatar.core.ModularAvatarMergeArmature>();
                ma.LockMode = nadena.dev.modular_avatar.core.ArmatureLockMode.NotLocked;
                ma.mergeTarget.Set(body.gameObject);
                check(ma.mergeTargetObject == body.gameObject, "MA target");
                var c = outfit.gameObject.AddComponent<OutfitBoneSync.OutfitBoneSync>();
                c.autoFollow = false;
                c.avatarRoot = root;
                if (legacy)
                {
                    c.records.Add(new OutfitBoneSync.OutfitBoneSync.BoneRecord
                    {
                        bone = finger, localScale = new Vector3(1.22f, 1.30f, 1.23f),
                        localPosition = finger.localPosition, localRotation = Quaternion.identity
                    });
                }
                var before = legacy ? new Vector3(1.5006f, 1.69f, 1.5129f) : new Vector3(1.22f, 1.3f, 1.23f);
                finger.localScale = before;
                var oldPosition = finger.localPosition;
                check(!OutfitBoneSync.Editor.BoneSyncCore.ApplySaved(c).applied && finger.localScale.Equals(before), "implicit migration");
                var result = OutfitBoneSync.Editor.BoneSyncCore.Apply(c, false);
                if (!withSource)
                {
                    check(!result.applied && result.warnings.Count > 0 && !c.IsInitialized &&
                          finger.localScale.Equals(before) && c.NeedsMigration == legacy, "atomic refusal");
                }
                else
                {
                    check(result.applied && c.IsInitialized, "apply: " + string.Join(" / ", result.warnings.ToArray()));
                    check(c.records.Count == 2 && c.records.TrueForAll(x => x.source == "Bind Pose"), "source");
                    check((finger.localPosition - target.localPosition).magnitude < 1e-6f, "position");
                    check(Mathf.Abs(finger.localScale.x - 1.23f * authored) < 1e-5f, "authored offset");
                    if (authored == 1) check(finger.localScale.Equals(target.localScale) &&
                                            finger.localPosition.Equals(target.localPosition), "exact match");
                    var repeat = OutfitBoneSync.Editor.BoneSyncCore.Apply(c, false);
                    check(repeat.applied && repeat.changedCount == 0, "second apply");
                    target.localScale = new Vector3(1.12f, 1, 1);
                    check(OutfitBoneSync.Editor.BoneSyncCore.ApplySaved(c).applied &&
                          Mathf.Abs(finger.localScale.x - 1.12f * authored) < 1e-5f, "follow");
                    OutfitBoneSync.Editor.BoneSyncCore.Restore(c, false);
                    check(finger.localPosition.Equals(oldPosition) && finger.localScale.Equals(before), "restore values");
                    check(!c.IsInitialized && c.NeedsMigration == legacy && c.records.Count == (legacy ? 1 : 0), "restore records");
                    if (legacy) check(c.records[0].localScale.x == 1.22f, "old record lost");
                }
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
                foreach (var mesh in meshes) UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }
}
