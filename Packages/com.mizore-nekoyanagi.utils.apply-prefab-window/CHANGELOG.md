# ChangeLog
## [2.0.0] (2025-12-26)
- **breaking**: UIを左右分割レイアウト（マスター・ディテール型）に刷新
- add: 左パネルで変更一覧を表示、右パネルで選択したOverrideの詳細を表示
- add: リサイズ可能な分割バー（ドラッグで左右パネル幅を調整可能）
- add: コンパクトなフィルタートグル表示
- add: オブジェクトパスの表示機能
- add: 変更総数の表示
- change: ヘッダー部分をコンパクト化
- change: ログセクションを右パネル下部に移動
- change: 左パネル幅の設定を永続化
- perf: リストとSerializedObjectのキャッシング最適化

## [1.2.0] (2025-12-26)
- add: セクション折り畳み機能を追加（全カテゴリで項目数表示付き）
- add: Object Overridesにプロパティ選択機能を追加（Component Overridesと同様のトグル操作）
- add: Prefab Variant層構造の可視化機能を追加（継承チェーンをツリー表示）

## [1.1.2]
- add: Component Overridesのプロパティ表示でSkinnedMeshRendererのBlendShape名を表示するようにした
- change: ウィンドウを開くメニューの場所を`Mizore -> Apply Prefab Window`から`Mizore -> Prefab Utils -> Apply Prefab Window`に変更
- change: ボタンの高さを少し小さくした
- change: ログの高さを少し小さくした
- change: 変更箇所が無い場合は項目の表示を省略するようにした
- fix: 選択中のオブジェクトが更新されないことがあるのを修正
- fix: RemoveGameObjectの確認メッセージに表示されるオブジェクト名がルートになっているのを修正

## [1.1.1] (2024-01-30)
- add: RemovedObjectのApply／Revertに対応
- add: prefabファイルと同じ値のプロパティだけをRevertする機能を追加
- change: ウィンドウ上でクリックして選択したコンポーネントでのみプロパティの変更内容を表示するようにした

## [1.0.2] (2023-12-09)
- コンポーネントのプロパティがnullの場合にエラーが出ることがあるのを修正

## [1,0,1] (2023-12-08)
- PackageManagerに対応

## [1.0.0] (2023-12-08)
- 公開