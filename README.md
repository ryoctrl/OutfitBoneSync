# Outfit Bone Sync（衣装のボーン合わせ）

開発版 2.0.0-beta.1 は、選択した衣装のボーンを改変後の体型に一度だけ合わせます。適用後は Transform を手で調整できます。自動追従、ビルド時の再計算、新しい管理コンポーネントの追加は行いません。

Unity では `Tools > ryoctrl > Outfit Bone Sync` を開きます。旧版の衣装はそのまま使えます。再適用すると手直しも上書きするため、対象と差分を確認してください。

[使い方・旧版の記録の扱い・スクリプト API](Packages/jp.mosin.outfit-bone-sync/README.md) · [リリース一覧](https://github.com/ryoctrl/OutfitBoneSync/releases) · [過去の 1.0.0 専用ガイド](docs/migration-1.0.md)

## 導入

VCC（VRChat Creator Companion）か ALCOM に、リポジトリ `https://vpm.mosin.jp/index.json` を追加し、プロジェクトに **Outfit Bone Sync（衣装のボーン合わせ）** を追加します。

## リポジトリの構成

- `Packages/jp.mosin.outfit-bone-sync/`: パッケージ本体。VPM（VRChat Package Manager）で配るのはこのフォルダの中身だけです。
- それ以外: VRChat 公式の雛形 [vrchat-community/template-package](https://github.com/vrchat-community/template-package) の Unity プロジェクトと Workflow です。
- `.github/workflows/dispatch-listing.yml`: 雛形にはない Workflow です。Build Release が成功したら、一覧リポジトリ [ryoctrl/vpm-listing](https://github.com/ryoctrl/vpm-listing) の Build Repo Listing を起動します。

## 版の公開

1. `Packages/jp.mosin.outfit-bone-sync/package.json` の `version` を上げて、main に push します。
2. Actions → **Build Release** → **Run workflow** を実行します（`gh workflow run release.yml -R ryoctrl/OutfitBoneSync` でも同じ）。`version` と同じ名前のタグと Release ができ、ZIP・unitypackage・package.json が添付されます。
3. Build Release が成功すると **Dispatch Listing Build** が自動で動き、一覧（`https://vpm.mosin.jp/index.json`）に新しい版が載ります。

## 設定（リポジトリ作成時に 1 回）

- Variable `PACKAGE_NAME`: `jp.mosin.outfit-bone-sync`（Build Release が使う）
- Secret `LISTING_DISPATCH_TOKEN`: 一覧リポジトリの Actions だけを操作できるトークン（作り方は [ryoctrl/vpm-listing の README](https://github.com/ryoctrl/vpm-listing#一覧を作り直すトークン)）

## ライセンス

MIT（[LICENSE](LICENSE)）
