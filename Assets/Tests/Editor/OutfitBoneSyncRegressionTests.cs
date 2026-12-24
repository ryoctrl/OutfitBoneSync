using NUnit.Framework;
using UnityEngine;

namespace Mosin.Tests
{
    public sealed class OutfitBoneSyncRegressionTests
    {
        // ネイル固有のデータや購入アセットは不要。親子2本の Bind Pose を持つ衣装で実行する。
        [TestCase(false, 1f, true, TestName = "PartialAdjustment")]
        [TestCase(true, 1f, true, TestName = "LegacyManualFitDoesNotReplaceRecords")]
        [TestCase(false, 1.1f, true, TestName = "RetainAuthoredScale")]
        [TestCase(true, 1f, false, TestName = "NoSourceLeavesLegacyUntouched")]
        public void FitOnceAndEdit(bool legacy, float authored, bool withSource)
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
                var c = legacy ? outfit.gameObject.AddComponent<OutfitBoneSync.OutfitBoneSync>() : null;
                if (legacy)
                {
                    c.avatarRoot = root;
                    c.autoFollow = true; // 旧シーンの保存値
                    c.records.Add(new OutfitBoneSync.OutfitBoneSync.BoneRecord
                    {
                        bone = finger, localScale = new Vector3(1.22f, 1.30f, 1.23f),
                        localPosition = finger.localPosition, localRotation = Quaternion.identity
                    });
                }
                var before = legacy ? new Vector3(1.5006f, 1.69f, 1.5129f) : new Vector3(1.22f, 1.3f, 1.23f);
                finger.localScale = before;
                var oldPosition = finger.localPosition;
                var result = OutfitBoneSync.Editor.OutfitBoneSyncMenu.FitOnce(outfit.gameObject, root);
                check(outfit.GetComponentsInChildren<OutfitBoneSync.OutfitBoneSync>(true).Length == (legacy ? 1 : 0), "new component");
                if (legacy) check(c.NeedsMigration && c.records.Count == 1 && c.records[0].localScale.x == 1.22f, "old record changed");
                if (!withSource)
                {
                    check(!result.applied && result.warnings.Count > 0 && finger.localPosition.Equals(oldPosition) &&
                          finger.localScale.Equals(before), "atomic refusal");
                }
                else
                {
                    check(result.applied && result.changedCount > 0, "apply: " + string.Join(" / ", result.warnings.ToArray()));
                    check((finger.localPosition - target.localPosition).magnitude < 1e-6f, "position");
                    check(Mathf.Abs(finger.localScale.x - 1.23f * authored) < 1e-5f, "authored offset");
                    var repeat = OutfitBoneSync.Editor.OutfitBoneSyncMenu.FitOnce(outfit.gameObject, root);
                    check(repeat.applied && repeat.changedCount == 0, "second apply");
                    var manualPosition = finger.localPosition + new Vector3(.003f, .001f, 0);
                    var manualScale = new Vector3(1.27f, 1.34f, 1.28f);
                    var manualRotation = Quaternion.Euler(4, 5, 6);
                    finger.localPosition = manualPosition;
                    finger.localRotation = manualRotation;
                    finger.localScale = manualScale;
                    target.localScale = new Vector3(1.12f, 1, 1);
                    var preview = OutfitBoneSync.Editor.BoneSyncCore.PlanOnce(outfit, root);
                    check(preview.CanApply && preview.ChangeCount > 0 && finger.localPosition.Equals(manualPosition)
                          && finger.localScale.Equals(manualScale) && Quaternion.Angle(finger.localRotation, manualRotation) < .01f,
                          "preview changed manual edits");
                    if (legacy)
                    {
                        check(OutfitBoneSync.Editor.BoneSyncCore.DetachKeepingPose(c) && c == null, "detach");
                        check(finger.localPosition.Equals(manualPosition) && finger.localScale.Equals(manualScale)
                              && Quaternion.Angle(finger.localRotation, manualRotation) < .01f, "detach changed pose");
                    }
                    var next = OutfitBoneSync.Editor.OutfitBoneSyncMenu.FitOnce(outfit.gameObject, root);
                    check(next.applied && Mathf.Abs(finger.localScale.x - 1.12f * authored) < 1e-5f, "explicit reapply");
                    check(outfit.GetComponent<OutfitBoneSync.OutfitBoneSync>() == null, "reapply created component");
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
