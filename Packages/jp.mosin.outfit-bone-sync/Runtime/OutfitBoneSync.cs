using System;
using System.Collections.Generic;
using UnityEngine;

namespace OutfitBoneSync
{
    /// <summary>旧シーンの設定・復元記録を読むための互換型。自動適用は行わない。</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("")]
    public class OutfitBoneSync : MonoBehaviour, VRC.SDKBase.IEditorOnly
    {
        [Tooltip("対象アバターのルート。未指定時は親の VRC Avatar Descriptor を使用")]
        public Transform avatarRoot;

        [Tooltip("基準アバター（配布元プレハブなど、改変前のアバター）。未指定時は元 FBX のボーン値を使用")]
        public GameObject referenceAvatar;

        // 旧シーンとのシリアライズ互換用。true が残っていても監視・再適用しない。
        [HideInInspector] public bool autoFollow;

        [Tooltip("旧版で記録した衣装ボーンの値")]
        public List<BoneRecord> records = new List<BoneRecord>();

        // 旧コンポーネントには新しいフィールドがない。シーンを開いただけでは移行しない。
        [HideInInspector] public List<BoneRecord> legacyRecords = new List<BoneRecord>();

        public bool IsInitialized => records.Count > 0 && records.TrueForAll(x => x != null && x.version == 1);
        public bool NeedsMigration => records.Count > 0 && records.Exists(x => x != null && x.version == 0);

        [Serializable]
        public class BoneRecord
        {
            public Transform bone;
            public Vector3 localPosition;
            public Quaternion localRotation;
            public Vector3 localScale;

            // 0.1.x の local* は計算にも使用していた。1.0 では復元専用。
            public int version;
            public Transform avatarBone;
            public GameObject reference;
            public Matrix4x4 restOffset; // 本体の基準行列の逆 × 衣装の基準行列
            public string source;
        }
    }
}
