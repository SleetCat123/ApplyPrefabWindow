# ApplyPrefabWindow UI改善設計書

**ターゲットバージョン: v2.0.0**

## 概要

ApplyPrefabWindowのUIを左右分割レイアウト（マスター・ディテール型）に改善し、使用感を向上させる。
UIの根本的な変更のため、メジャーバージョンアップ（v1.2.0 → v2.0.0）とする。

## 現状の課題

### 1. 視認性の問題
- Object/Component Overridesを展開すると詳細がリスト内に埋め込まれ見づらい
- 選択中のアイテムと詳細の関係が分かりにくい

### 2. 操作性の問題
- Component Filterがスクロール領域内にあり、スクロールすると見えなくなる
- 一覧と詳細を行き来する際に位置を見失いやすい
- 複数のOverrideを素早く切り替えて確認しにくい

### 3. フィードバックの問題
- ログセクションが最下部で、Apply/Revert結果を確認しにくい

---

## 新UIレイアウト設計

### 全体構成

```
┌─────────────────────────────────────────────────────────────────────┐
│ [↻ Refresh] Root: Instance    Prefab: Example.prefab    [Open]     │
│ Hierarchy: ◆ Base → ◇ Variant → ● Current                         │
├───────────────────────┬─────────────────────────────────────────────┤
│                       │                                             │
│   左パネル            │   右パネル                                  │
│   (ナビゲーション)    │   (詳細表示)                                │
│                       │                                             │
│   - フィルター        │   - 選択中Overrideの詳細                    │
│   - 変更一覧          │   - プロパティ一覧                          │
│   - アクションボタン  │   - 個別Apply/Revert                        │
│                       │                                             │
├───────────────────────┼─────────────────────────────────────────────┤
│                       │ ログセクション                              │
└───────────────────────┴─────────────────────────────────────────────┘
```

### 上部ヘッダー（共通エリア）

```
┌─────────────────────────────────────────────────────────────────────┐
│ [↻] Root: EnemyInstance    Prefab: Enemy.prefab (Variant)  [Open]  │
│     Hierarchy: ◆ Base → ◇ EnemyVariant → ● Current (3 layers)      │
└─────────────────────────────────────────────────────────────────────┘
```

- Refreshボタン
- Root/Prefab情報（コンパクト表示）
- Prefab階層のビジュアル表示
- Open Prefabボタン

### 左パネル（ナビゲーション）

```
┌───────────────────────┐
│ Filter                │
│ ☑Add ☑Remove ☑Over.  │
├───────────────────────┤
│ Components            │
│ [All][Transform][+2]  │
├───────────────────────┤
│ Changes: 12           │
│ ─────────────────────│
│ ▼ Added (2)           │
│   ○ ChildObject       │
│   ○ AnotherChild      │
│ ▼ Overrides (8)       │
│   ● Transform    ★    │
│   ○ BoxCollider       │
│   ○ MeshRenderer      │
│ ▶ Removed (2)         │
├───────────────────────┤
│ ☑ Confirm on Apply    │
│ ☑ Confirm on Revert   │
├───────────────────────┤
│ [Apply All Children]  │
│ [Revert All Children] │
│ [Revert Same Value]   │
└───────────────────────┘
```

#### 左パネルの要素

1. **フィルタートグル**: Add/Remove/Overrideをコンパクトに横並び
2. **コンポーネントフィルター**: チップ形式で選択可能
3. **変更一覧**:
   - カテゴリごとに折り畳み可能
   - 選択中アイテムに★マーク
   - 変更量インジケータ（●=多数、○=少数）
4. **確認オプション**: Confirm on Apply/Revert
5. **一括アクションボタン**: Apply All/Revert All/Revert Same Value

### 右パネル（詳細表示）

```
┌─────────────────────────────────────────────────────────────────────┐
│ ★ Transform                                           [Select ↗]   │
│ Path: Root/Child/GrandChild                                        │
├─────────────────────────────────────────────────────────────────────┤
│ [Apply All] [Revert All] [Revert Same Value]                        │
├─────────────────────────────────────────────────────────────────────┤
│ ▼ Position                    Prefab → Instance                     │
│   ┌─────────────────────────────────────────────────────────────┐   │
│   │ X:    0.00   →    1.50                         [A] [R]      │   │
│   │ Y:    0.00   →    2.00                         [A] [R]      │   │
│   │ Z:    0.00   =    0.00                         (unchanged)  │   │
│   └─────────────────────────────────────────────────────────────┘   │
│ ▼ Rotation                                                          │
│   ┌─────────────────────────────────────────────────────────────┐   │
│   │ Y:    0.00   →   90.00                         [A] [R]      │   │
│   └─────────────────────────────────────────────────────────────┘   │
│ ▶ Scale (no changes)                                                │
├─────────────────────────────────────────────────────────────────────┤
│ ◀ Prev                    [3 / 8]                      Next ▶       │
└─────────────────────────────────────────────────────────────────────┘
```

#### 右パネルの要素

1. **ヘッダー**: 選択中オブジェクト名、パス、Selectボタン
2. **アクションボタン**: 選択アイテム専用のApply/Revert
3. **プロパティ一覧**:
   - グループ化（Position/Rotation/Scaleなど）
   - 変更あり/なしの視覚的区別
   - 個別プロパティごとのApply/Revert
4. **ナビゲーション**: Prev/Nextで前後のOverrideに移動

### 下部ログセクション

```
┌─────────────────────────────────────────────────────────────────────┐
│ Log (3)  [Clear]                                    [▼ 展開/折り畳み]│
│ ✓ Applied Transform.position to Prefab                              │
│ ✓ Applied Transform.rotation to Prefab                              │
│ ✗ Failed: Collider is missing reference                             │
└─────────────────────────────────────────────────────────────────────┘
```

- 成功/失敗アイコン
- 折り畳み可能
- クリアボタン

---

## 実装計画

### Phase 1: 基盤実装（左右分割レイアウト）

1. **レイアウト分割の基盤**
   - `OnGUI`を`DrawHeader`、`DrawLeftPanel`、`DrawRightPanel`、`DrawLogSection`に分割
   - 左右パネルの幅管理（固定幅または比率）
   - スクロール領域の分離

2. **新規フィールドの追加**
   ```csharp
   float leftPanelWidth = 280f;           // 左パネル幅
   Vector2 scrollLeft;                     // 左パネルスクロール
   Vector2 scrollRight;                    // 右パネルスクロール
   Object selectedOverrideItem;            // 選択中のOverride項目
   ```

### Phase 2: 左パネル実装

1. **コンパクトフィルター**
   - 横並びトグル（Add/Remove/Override）
   - コンポーネントフィルターのチップ表示

2. **変更一覧**
   - カテゴリ別折り畳みリスト
   - 選択状態のハイライト
   - クリックで右パネルに詳細表示

3. **アクションボタン**
   - 一括Apply/Revert/Revert Same Value

### Phase 3: 右パネル実装

1. **詳細ヘッダー**
   - 選択中オブジェクト情報
   - パス表示
   - Selectボタン

2. **プロパティ表示**
   - グループ化表示
   - 変更あり/なしの区別
   - 個別Apply/Revert

3. **ナビゲーション**
   - Prev/Nextボタン
   - インデックス表示

### Phase 4: 追加機能

1. **ログセクション改善**
   - 成功/失敗アイコン
   - 折り畳み機能

2. **UX改善**
   - 選択状態の永続化
   - キーボードショートカット対応

---

## UI定数

```csharp
// パネル幅
const float LEFT_PANEL_MIN_WIDTH = 200f;
const float LEFT_PANEL_DEFAULT_WIDTH = 280f;
const float LEFT_PANEL_MAX_WIDTH = 400f;

// ボタンサイズ
const float BUTTON_WIDTH_SMALL = 50f;      // Apply/Revert
const float BUTTON_WIDTH_MEDIUM = 100f;    // Refresh
const float BUTTON_WIDTH_LARGE = 150f;     // Apply All Children

// その他
const float HEADER_HEIGHT = 50f;
const float LOG_SECTION_HEIGHT = 100f;
const float ITEM_HEIGHT = 20f;
```

---

## 互換性

- Unity 2019.4以降をサポート
- 既存の機能は全て維持
- 設定値（フィルター状態など）は従来通りEditorPrefsで保存

---

## ファイル構成

変更対象:
- `ApplyPrefabWindow.cs` - メインUI実装の大幅改修
- `PrefabWindowUtility.cs` - 必要に応じてヘルパー追加

新規作成なし（既存ファイルの改修のみ）

---

## 成功基準

1. 左パネルで一覧を見ながら、右パネルで詳細を確認できる
2. フィルターが常に見える状態を維持
3. 複数のOverrideを素早く切り替えて確認可能
4. 操作ログが見やすい位置に表示される
5. 既存機能が全て動作する
