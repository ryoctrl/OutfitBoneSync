#if OBS_NDMF
using nadena.dev.ndmf;
using OutfitBoneSync.Editor;
using UnityEngine;

[assembly: ExportsPlugin(typeof(OutfitBoneSyncPlugin))]

namespace OutfitBoneSync.Editor
{
    /// <summary>MA の統合前にビルド用コピーから旧コンポーネントだけを除去する。</summary>
    public class OutfitBoneSyncPlugin : Plugin<OutfitBoneSyncPlugin>
    {
        public override string QualifiedName => "outfitbonesync";
        public override string DisplayName => "Outfit Bone Sync（衣装のボーン合わせ）";

        protected override void Configure()
        {
            var seq = InPhase(BuildPhase.Resolving);
#if OBS_MA
            seq = seq.BeforePlugin("nadena.dev.modular-avatar");
#endif
            seq.Run("Remove legacy Outfit Bone Sync components", ctx =>
            {
                foreach (var c in ctx.AvatarRootObject.GetComponentsInChildren<OutfitBoneSync>(true))
                    Object.DestroyImmediate(c);
            });
        }
    }
}
#endif
