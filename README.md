# 危機合約：尖塔行動 (Contingency Contract: Spire)

《殺戮尖塔 2（Slay the Spire 2）》動態章節難度縮放與危機合約挑戰模組（內部 ID：`ActDifficultyScaler`）。

> 針對模組角色「前期發育吃力、後期數值膨脹」的痛點設計：第 1 幕維持原版體驗，第 2 幕起依設定逐步提高敵方數值，並結合受《明日方舟》危機合約與尖滅測試啟發的階段式詞條挑戰、多人協同協議與結算計分系統。

---

## 核心特色

- **章節動態難度縮放（Dynamic Act Scaling）**
  - 於角色選擇介面提供可拖曳、可收合的黑金／紅黑戰術控制面板。
  - 第 1 幕預設原版數值；第 2 幕套用初始增幅（血量 / 攻擊 / 格擋 %）；第 3 幕起每幕額外疊加 `1.5×` 初始增幅。
  - 內建敵方攻擊倍率上限與單下傷害上限，避免後期防禦完全失效。
- **危機合約系統（52 個詞條家族・106 個等級）**
  - 涵蓋 6 大分類：**終極協議（Apex）**、**敵方強化（EnemyBuff）**、**玩家限制（PlayerLimit）**、**經濟與回復（Economy）**、**特殊規則（SpecialRule）** 與 **多人專屬（Multiplayer）**。
  - **終極協議**（如 `火與鋼`、`風蝕高地`、`鉛封行動` 等）具高難度與高風險評分，簽署時會同步發放即時戰術獎勵（每局限簽 2 個）。
  - 強調「機制反制」與適度正回饋設計，並對每回合敵方疊甲詞條加入衰減機制。
- **6 項支援合約（藍色輔助模式）**
  - 開局前可選用正面輔助詞條（如備戰、軍械、突擊、技巧、重部署、經費充足）；啟用時該局危機評分固定計為 `0` 分（支援模式）。
- **多人連線同步支援**
  - 支援多人房主同步設定、多人專屬協同詞條（例如 `協同：獵殺標記` 依存活人數調整傷害並同步全隊攻擊意圖預覽），已通過 4 人連線實測。
- **19 種自訂狀態效果與專屬狀態牌**
  - 內建 19 個自訂 `ModPowerTemplate` 狀態效果、22 張原創高解析戰術圖示，以及自訂狀態牌 `【險峻地塊】`（不可打出、保留、隨機插入手牌，位於手牌最左或最右時自動消耗並給予格擋）。
- **局內 HUD、內建圖鑑與離線網頁圖鑑**
  - 右上角即時顯示目前樓層、動態縮放倍率、危機等級與生效詞條。
  - 遊戲內建分類詞條圖鑑，另附單一檔案可離線開啟的互動網頁圖鑑 [危機合約尖塔行動_詞條圖鑑.html](危機合約尖塔行動_詞條圖鑑.html)（含危機等級與分數即時模擬器）。
- **多語系支援**
  - 支援繁體中文（`zht`）、簡體中文（`zhs`）與英文（`eng`）。

---

## 環境需求與相依模組

- **遊戲版本**：Slay the Spire 2 `v0.114.0+`（測試版本：`v0.115.0`）
- **必要相依模組**：`STS2-RitsuLib` (`>= 0.6.12`，可於 Steam 工作坊訂閱)

---

## 玩家安裝方式

1. 於 Steam 工作坊訂閱並啟用 **`STS2-RitsuLib`**。
2. 前往本儲存庫右側的 **Releases** 頁面下載最新版本的 `危機合約尖塔行動_vX.Y.Z.zip` 並解壓縮。
3. 將解壓縮後的 `ActDifficultyScaler` 資料夾複製到遊戲目錄下的 `mods\` 資料夾（或直接雙擊壓縮包內的 `一鍵安裝模組.bat`）：
   ```text
   <Steam安裝路徑>\steamapps\common\Slay the Spire 2\mods\ActDifficultyScaler\
   ```
4. 啟動遊戲，在模組清單確認啟用即可。

---

## 從原始碼編譯（開發者用）

### 需求
- [.NET 9.0 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)
- 本機已安裝《殺戮尖塔 2》與 Steam 工作坊的 `STS2-RitsuLib`

### 編譯指令
若你的 Steam 安裝路徑與預設（`C:\steam\...`）不同，可透過 MSBuild 參數覆寫路徑：

```powershell
dotnet build -c Release `
  -p:Sts2GameDir="你的\Steam\steamapps\common\Slay the Spire 2" `
  -p:RitsuLibDir="你的\Steam\steamapps\workshop\content\2868840\3747602295"
```

- 編譯完成後預設會自動部署至 `$(Sts2GameDir)\mods\ActDifficultyScaler`。
- 若遊戲執行中不想觸發自動部署，可加上 `-p:SkipDeploy=true`。

---

## 專案結構

```text
ActDifficultyScaler/
├── Entry.cs                         # 模組進入點、Harmony 補丁與事件註冊
├── DifficultyConfig.cs              # 動態難度設定與狀態資料模型
├── DifficultyCombatModel.cs         # 傷害 / 格擋縮放與詞條戰鬥邏輯
├── EnemyHpPatches.cs                # 敵方血量縮放與意圖同步補丁
├── ContractDefinitions.cs           # 52 個危機詞條家族與 6 個支援合約定義
├── ContractRewards.cs               # 終極協議即時獎勵發放邏輯
├── ContractMultiplayerSync.cs       # 多人連線設定與狀態同步
├── CustomPowers.cs                  # 19 個自訂狀態效果實作
├── RuggedTerrainCard.cs             # 自訂狀態牌【險峻地塊】
├── DifficultyPanel.cs               # 角色選擇介面設定面板
├── DifficultyHudPanel.cs            # 局內右上角戰術 HUD
├── ContractSelectionOverlay.cs      # 階段式詞條三選一介面
├── ContractCodexOverlay.cs          # 遊戲內建詞條圖鑑
├── ContractSettlementPanel.cs       # 結算評分與風險報告面板
├── TacticalTheme.cs                 # 黑金／紅黑戰術 UI 主題樣式
├── mod_manifest.json                # 模組資訊與相依宣告
├── assets/                          # 22 張原創戰術圖示 PNG
├── localization/                    # 多語系翻譯檔 (zht / zhs / eng)
└── 危機合約尖塔行動_詞條圖鑑.html       # 離線單檔互動詞條圖鑑
```
