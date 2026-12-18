using System;
using System.Collections.Generic;
using UnityEngine;

namespace OutfitBoneSync
{
    /// <summary>
    /// 衣装のボーンを、アバターのボーンの改変（Position・Rotation・Scale を元のアバターから変えた分）に合わせる。
    /// 衣装のルートに付ける。基準姿勢の差と、元に戻すための適用直前の値を分けて保存する。
    /// アップロード時（と Play Mode）は、NDMF があれば Modular Avatar の処理より前にもう一度合わせてから、このコンポーネントを消す。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Outfit Bone Sync/衣装のボーン合わせ")]
    public class OutfitBoneSync : MonoBehaviour, VRC.SDKBase.IEditorOnly
    {
        [Tooltip("対象アバターのルート。未指定時は親の VRC Avatar Descriptor を使用")]
        public Transform avatarRoot;

        [Tooltip("基準アバター（配布元プレハブなど、改変前のアバター）。未指定時は元 FBX のボーン値を使用")]
        public GameObject referenceAvatar;

        [Tooltip("自動追従: アバターのボーン変更時に衣装へ再適用（編集時）")]
        public bool autoFollow = true;

        [Tooltip("適用前の衣装ボーンの値（自動記録）")]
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
