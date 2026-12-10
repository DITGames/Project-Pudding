# CLAUDE.md

このファイルは、Claude Code をはじめとする AI アシスタントが本リポジトリで作業する際のガイドです。

## プロジェクト概要

**Project-Pudding**（WabisabiAndons）は Unity 6 製のゲームプロジェクト。
**コインプッシャー（物理）** と **バトル（リアルタイム進行）** を接続したハイブリッド構成が中核。
バトルはタワーディフェンス方式へ改修中（PP-00056）。旧方式（コインゲージ・行動コスト・スキル・ユニット AI・コマンド入力・敵のプッシャー）は撤去済みで、
今は、プッシャーで落ちたコインからユニットが生まれてバトル画面の道を右へ進み、バトル定義のウェーブで出てくる敵と戦い、敵の拠点を壊すとクリア、味方の拠点が壊れるとゲームオーバーになる。

- Unity: `6000.3.17f1`（`ProjectSettings/ProjectVersion.txt`）
- レンダーパイプライン: URP 17.3.0
- 入力: **新 Input System のみ**（`activeInputHandler: 1`。`UnityEngine.Input` の旧 API は使用不可）
- 主要シーン: `Assets/Scenes/Check/S_BattleCheck.unity`（新しいプッシャーとバトルを組み込んだシーン。CLI 検証もこのシーンで行う）、`Assets/Scenes/Prototype/` 配下（`Prototype_#1.unity` はビルド対象。旧プッシャーの構成のまま変更しない。撤去したスクリプトの外れたコンポーネントだけは外してある）

## ビルド・実行

Unity Editor でシーンを開いて Play するのが唯一の実行手段。CLI ビルドスクリプトやテストは未整備。

- `Assets/`, `Packages/`, `ProjectSettings/` のみがバージョン管理対象（`Library/`, `Temp/`, `Build/` は ignore）
- **`.asmdef` は 1 つも存在しない**。全ランタイムコードが `Assembly-CSharp`、`Editor/` 配下が `Assembly-CSharp-Editor` にコンパイルされる
- テストアセンブリは未作成（`com.unity.test-framework` は導入済みだが未使用）
- CI / lint / formatter の設定なし。検証はエディタ上のコンパイル通過と Play テストで行う

## ディレクトリ構成

```
Assets/
├── Scripts/
│   ├── PPCore/              # バトルシステム本体（進行・ユニット・状態異常・入力・View・データ定義）
│   ├── AttributeUtility/    # Label / EditCondition などインスペクタ用属性
│   ├── CustomConsole/       # タグ付きログ + 専用コンソールウィンドウ
│   ├── RecentAssetsWindow/  # 最近開いたアセットのエディタ拡張
│   └── *.cs                 # 旧プッシャーの初期プロトタイプ（Coin*, PusherTableController 等）。Prototype のシーン専用
├── GameData/                # ScriptableObject 実データ（エフェクト・カタログ・パーティ・ユニット・ステージ）
├── Prefab/, Scenes/, Texture/, Settings/, PysicsMaterials/
Packages/, ProjectSettings/
```

## アーキテクチャ

### PPCore の構成

バトルシステムは `PPCore`（namespace `PPCore`）の **単一レイヤ**。別プロジェクトでの再利用は想定しない。
Project-Pudding の仕様（属性・コイン・ゲージ等）をどの型にも直接書いてよい。

```
PPCore/
├── Battle/
│   ├── Core/          # 進行（BattleManager / BattleContext / PPBattleRules / PPBattleRunner / バトル専用の時計 / ログ）
│   ├── Command/       # コマンド（攻撃・アイテム・入れ替え・逃走）
│   ├── Judge/         # ダメージ情報・ダメージ計算
│   ├── Targeting/     # 対象範囲・ターゲットリゾルバ・死亡対象の代替
│   ├── Reaction/      # リアクション（反撃等）
│   ├── Units/         # ユニット・パーティのランタイム、パラメータ、属性の列挙と表示名定数
│   ├── Integration/   # プッシャーとバトルの橋渡し(コインの中身の抽選・落ちたコインからのユニット生成)
│   ├── Wave/          # ウェーブの定義(ノード(開始・分岐・待機・スポーン)と線・出す敵・条件)と進行・目標難易度へのレベルの割り振り
│   ├── StatusEffect/  # ステータスエフェクト本体・振る舞い・持続条件・スタック消費ルール・インスペクタ用属性
│   ├── Input/         # キー設定（変更できる操作と既定の割り当て）
│   └── View/          # バトル UI の View とステータスソース
├── Pusher/            # プッシャー（押し出し板・落下検出・コイン投入）
├── Map/               # マップの周回（マップ定義・生成・進行状態・マスのイベント・マップの画面）と、画面をまたぐ一覧・札の部品
├── Catalog/           # ID → アセットの解決
├── Settings/          # ランタイム設定
├── Save/              # ユーザーデータ（閲覧済みのユニットなど、ランをまたいで残すもの）のセーブ
└── Editor/            # ピッカー・ユニット作成ツール
```

**ファイルの切り方**

- 役割が近い小さな型（interface と実装、基底と派生、定義とランタイム、同じ分類の条件やノード）は 1 ファイルにまとめる。目安は 1 ファイル 500 行前後まで
- **`MonoBehaviour` / `ScriptableObject` / `EditorWindow` は 1 クラス 1 ファイル**（ファイル名 = クラス名）。Unity がファイルと型を対応付けるため、他のファイルへ混ぜない。逆に、これらのファイルへ補助の通常クラスや interface を同居させるのは問題ない
- `[SerializeReference]` で保持される通常クラス（状態異常の振る舞い定義・持続条件・スタック消費ルール等）は**クラス名と namespace を変えない**。アセットに型名で保存されているため、変える場合は `[MovedFrom]` が必要

**型の命名と継承の現状**

- `BattleManager`, `BattleUnit`, `StatusEffect`, `Parameter` など一部の型は `PP` プレフィックスを持たない
- `PPBattleUnit : BattleUnit`、`PPBattleParty : BattleParty`、`PPBattleRules : BattleRules`、`PPUnitDefinition : UnitDefinition` のような基底・派生のペアがある
- 新しく追加する型は `PP` プレフィックスを付ける

### バトル進行

`BattleManager`（`PPCore/Battle/Core/BattleManager.cs`）がすべての中心。

- `BattleContext` が 1 バトル分の状態を保持（`AllyParty` / `EnemyParty` / `Rules` / `Clock` / `Timers` / `Reward` / `Environment`）
- `BattleStateMachine` の `BattleState`: `BattleStart → CommandInput → ActionExecution → ResultCheck → BattleEnd`
- コマンドは `ActionQueue` に積んで `ExecuteNextCommand()` / `ExecuteAllCommands()` で実行（演出は待たない）
- `AdvanceTime()` がバトル専用の時計を進め、期限の来たタイマーを発火する。状態異常（発生間隔 × 回数）はこの時計で進む
- コマンドを積む役は道の上の戦闘だけ。攻撃範囲に敵か拠点があれば止まり、クールタイム（`AttackInterval`。当ててから次のキャストを始められるまで。歩行中・待機中・押し戻され中も減る）が明けてからキャスト（`AttackCastTime`。攻撃範囲に相手がいなくなるか押し戻されると最初から）に入り、終わるたびに `PPAttackCommand` を対象付きで実行する。攻撃 1 周の秒数は `PPUnitDefinition.AttackCycle`（攻撃は必ず当たり、会心は無い）
- バトル画面の道の上のユニットは `BattleContext.Field`（`PPBattleFieldState`）が位置（味方拠点からの距離）で持ち、`AdvanceTime()` が相手の拠点へ向けて進めて拠点の手前（`PPBattleField` の「拠点の手前で止まる距離」）で止め、攻撃範囲の敵との戦闘とノックバック（HP の区切り・攻撃の確率。押し戻す距離は `PPBattleField` の共通値）を進める。生み出すのは `BattleManager.SpawnFieldUnit()`
- 攻撃範囲(`AttackRangeStart`〜`AttackRangeEnd`)は、お互いの体の端のすき間(中心の差 − 両者の `BodyRadius`。0 未満は 0)を手前の端として、相手の体(手前の端〜奥の端 = すき間 + 相手の直径)で測る。前方の生きた敵の体が始まり〜終わりに少しでも重なれば攻撃でき(`PPBattleFieldState.IsGapInRange`)、単体は最も近い敵、範囲は全員に当たる。始まりが 0 より大きいユニット(遠距離型。`IsRanged`。0 は近距離型。プレイヤー向けの画面はこの型だけを出す)は、体がまるごと始まりより手前にいる敵には攻撃できず、止まって待つ(奥の敵か拠点が範囲にあれば攻撃する)。前進は敵の手前の端が終わりに入る位置で止まり、生きた敵の体の端を越えない(押し戻しは対象外)
- 道の両端には拠点（`PPFieldBase`。HP だけを持つ無属性のユニット）を `BattleManager.SetFieldBase()` で置く。相手の拠点の手前の線が攻撃範囲の終わりまでに入った位置がそのユニットの進める限界で、そこで止まる(始まりは見ない)。単体攻撃は敵ユニットが攻撃範囲にいないときだけ拠点を攻撃し、範囲攻撃は攻撃範囲の敵すべてと拠点へ同時に当てる。設定は `PPBaseSettings` で、敵の拠点はバトル定義、味方の拠点は全バトル共通の `PPRuntimeSettings` の「味方拠点の既定」が持つ（`PPBattleRunner.ResolveAllyBase()` の 1 か所で決める。プレイ中の一時強化や報酬の恒久強化は、ここで既定に重ねた新しい設定を返す形で足す）。敵の拠点の HP は `PPBattleRunner.ResolveEnemyBase()` で、マップのマスの通常戦・エリートなら定義の HP にその階層の拠点HP倍率（`PPMapDefinition.GetEnemyBaseScale`。範囲の中の位置はマップのシードとマスから決める `PPMapProgress.GetNodeRoll` で、同じマスはいつも同じ）を掛けて 100 単位に四捨五入（下限 100。1〜1 なら掛けず丸めない。計算は `PPBaseHpScaleRange`）する。ボスは倍率なし。デバッグバトルはバトルエディタのテストの設定の「拠点HP倍率」、単体の Play は `PPBattleRunner` の「敵拠点HPの倍率」の 1 つの値を掛ける（既定 1）。勝敗は `PPBaseResultChecker`（拠点の破壊）が決め、拠点の被ダメージと HP の割合の変化は `OnBaseDamaged` / `OnBaseHpRatioChanged` で購読できる
- 敵はバトル定義（`PPBattleDefinition`）のウェーブ（`PPWaveDefinition`。中身は `PPWaveGraph`）で出す。ウェーブはノードと線で組む。ノードは開始（`PPWaveStartNode`。1 つだけで識別子は `start`。バトル開始で 1 回だけ出口「次へ」へ進む）・分岐（`PPWaveBranchNode`。たどり着いたその場で条件を判定し「はい」「いいえ」へ進む。条件が無ければ「はい」）・待機（`PPWaveWaitNode`。たどり着いたら待ち始め、待っている途中ならやり直し、条件が成り立ったら出口「次へ」へ進んで待つのをやめる。条件が無ければすぐ進む）・スポーン（`PPWaveSpawnNode`。たどり着くたびに新しい回として出す敵の表（`PPWaveSpawn`。ユニット・数（0 で無限）・間隔・最初の待ち）を出し始め、出口は「出し始めたら」「出し終えたら」「全滅したら」。「一度きり」なら 2 回目以降は出さず出口も進まない）の 4 種類で、線（`PPWaveLink`。元のノード・出口（`PPWavePort`）・先のノード）は 1 つの出口から何本でも出せる。ノードは識別子（GUID）で線とつながり、名前は表示だけ。`[SerializeReference]` は使っていない（種類ごとのリストで持つ）。条件（`PPWaveStartCondition` の行の一覧）は分岐と待機が持ち、種類は時間・スポーンの全滅・拠点の被ダメージ・拠点の HP の割合・マップの層の深さ・ユニットの出現数・エリート戦か。行ごとに「前の行とのつなぎ（または / かつ）」と「否定」を持ち、かつ でつながった行が 1 つの組、組どうしは または（組の分け方と性質の判定は `PPWaveConditionGroups`。きっかけは上から見て最初に成り立った組）。層の深さ・エリート戦は分岐だけに置け（`IsAllowedInWait`）、分岐には待ち始めから数える条件（時間・被弾・待ち始めからの出現数）を置けない（`IsAllowedInBranch`）。「1 度だけ」は待機だけで、その行を含む組で進んだら使用済みになり、以降は（否定でも）成り立たない。否定は「その条件が今成り立っていない」で、全滅の否定だけは「対象の最新の回が今全滅していない」で見る。全滅の行（否定でないもの）は、待機が進んだ時点ですでに全滅していた対象の回では（どの組で進んだかによらず）もう進まない（同じ全滅で 2 度は進まない）。1 フレームの中は「待っている全待機の条件と出す予定のスポーンを集める → まとめて進め・出し始める → 線の先へたどり着かせる」の順に進めるため、ノードの並び順で結果は変わらない（待ち始めた待機は同じフレームのうちにもう一度判定する）。1 つの待機は 1 フレームに 1 回まで進み、1 つのスポーンは 1 フレームに 1 回まで出し始める（同じフレームに何度たどり着いても、出し始めた後に来た分も含めて 1 回にまとめ、次のフレームへは回さない）。数が無限の行を含むスポーンは出し終えも全滅も起こらない。線で前へ戻すと繰り返しになる。層の深さの条件は、マップの開始のマスを 0、1 層進むごとに +1 とした深さを「以上・以下・ちょうど」で比べる(深さは `PPWaveRunner.Depth` で読める)。エリート戦の条件は、マップのエリートのマスのバトルで成り立つ(否定すると通常戦・ボス戦で成り立つ。`PPWaveRunner.IsElite`)。深さとエリート戦かはバトルが始まる前に決まる性質として `PPWaveBattleTraits` にまとめ、その行だけでできた分岐は `PPWaveBranchNode.EvaluateStatic` で結果が決まる。`PPWaveGraph.CollectReachable(traits)` は、開始から線をたどって届くノードを集め、結果の決まる分岐ではその出口だけをたどる(ほかの条件は成り立ち得るものとして見る)。`PPWaveDefinition.CollectUnits(traits)` は、そうして届くスポーンの敵の種類を集める(引数なしの `CollectUnits()` は全スポーン)。出現数の条件は、道に出たユニット（`BattleManager.OnFieldUnitSpawned`。倒されたものも含む累計で、拠点は含まない）を味方・敵・全体で数え、「x 体以上」で比べる。数え始めは「バトル開始から」か「待ち始めから」(待ち始めるたびに数え直す)。敵のレベルは、マップのマスなら階層の目標難易度（通常戦・エリート）へ割り振ったもの、ボスはマップ定義で手で決めたもの。割り振りも手で決めたレベルも、そのバトルの深さ・エリート戦で集めた種類(`PPBattleRunner.EnemyUnits`。レベルは `WaveRunner.Levels`)だけを対象にする。ノードへのたどり着き・待機が進んだこと・分岐の判定・出し始め・出し終え・全滅・敵を出したことは `PPWaveRunner` の `OnNodeReached` / `OnWaitFired` / `OnBranchEvaluated` / `OnSpawnStarted` / `OnSpawnFinished` / `OnSpawnWiped` / `OnEnemySpawned` で購読でき、今の様子は `GetStatus`（ノードごとのたどり着いた回数・待っているか・出し始めた回数・出している最中の回の数・最後に満たした組の番号など）・`IsGroupSatisfied`（組）・`GetConditionProgress`（行の今の値と成り立ちか。経過秒・被弾の回数・HP の割合・出現数など）・`GetLatestRun` / `GetLatestRunRow`（最新の回と表の行の出した数・生存数・次に出るまでの秒）・`GetSpawnedCount` で読め、待ち始め・待機の進み・分岐の「はい」「いいえ」・出し始め・出し終え・全滅・一度きりで出さなかったことは `History`（新しい 300 件まで）に時刻付きで残る（`PPBattleRunner.WaveRunner` から。読み取りの型は `PPWaveRuntimeStatus.cs`。どれも判定には影響しない）。定義の誤り（識別子の空・重なり・見つからない線の先・ない出口からの線・開始へ入る線・開始から届かないノード・待ちの無い繰り返し・条件の無い分岐や待機・その種類のノードに置けない条件・見つからない全滅の対象・決して成り立たない組・否定だけですぐ成り立つ組・どのバトルでも成り立つ深さ・エリート戦の条件・出す敵の無いスポーン・無限のスポーンの「出し終えたら」「全滅したら」の線など。`PPWaveGraph.Validate`）は `PPBattleDefinition.OnValidate` が警告する。階層ごとの目標難易度（マップ定義の階層の「難易度(通常戦)」「難易度(エリート)」。`PPMapDefinition.GetTargetDifficulty`）へは、`PPWaveLevelAllocator` が敵の種類を全員 Lv1 から始め、重みで選んだ種類を +1 レベルして（選ばれた種類の重みに `PPRuntimeSettings` の「割り振りで選ばれた種類の重みに掛ける値」（既定 0.7）を掛けて正規化し直す）、種類ごとの難易度ポイントの合計が目標に届くまで繰り返す（最後の 1 回は越える前と後の近い方で止める。Lv1 で目標を超えるならレベルを足さない）。ボスは割り振らず、マップ定義の「ボスの敵のレベル」（`PPUnitLevelEntry`。載っていない種類は Lv1）で戦う
- バトルの始まり方は 3 通り（マップのマス・Editor のデバッグバトル・シーンの単体 Play）で、`PPBattleRunner.CreateContext()` が味方パーティ・バトル定義・目標難易度（ボスは手で決めたレベル）・層の深さ・エリート戦かを決める(決めた値は `PPBattleRunner` の `Battle`・`StartSource`・`TargetDifficulty`（手で決めたレベルなら負）・`Difficulty`（レベルを決めた後の難易度）・`Depth`・`IsElite`・`Traits` で読める。単体の Play とデバッグバトルの目標難易度は、`PPBattleRunner` の「目標難易度」とバトルエディタのテストの「目標難易度」。マップのマスは `PPMapBattleRequest.Depth`。単体の Play は `PPBattleRunner` の「層の深さ」、デバッグバトルはテストの「深さ」で決め、どちらも既定は 1 = マップの最初のバトルのマス。エリート戦かは、マップのマスは `PPMapBattleRequest.IsElite`(マスの種類がエリート)、単体の Play は `PPBattleRunner` の「エリート戦として遊ぶ」、デバッグバトルはテストの「エリート戦」で、ウェーブの条件と出る敵の収集にだけ効き目標難易度は変えない)。デバッグバトル（バトルエディタの「テスト」。開いているバトル定義を遊ぶ。`PPBattleTestGUI`）の設定はこの PC の EditorPrefs に保存し、Play へは SessionState で渡す（`PPDebugBattleSession` が渡し、Play を止めると元の開始シーンへ戻す。受け取りは `PPDebugBattleLauncher`）
- **拡張ポイントはすべて差し替え可能なインターフェース**として `BattleRules` / `BattleManager` に生えている：
  `IRandomProvider`, `ITargetFilter`, `IDeadTargetPolicy`, `IBattleResultChecker`, `IBattleLogger`
- リアクション（反撃等）は `IBattleReaction` + `ReactionTrigger` で、`DispatchReactions()` がキュー先頭へ割り込む。`MaxReactionPerEvent` で暴走を抑止
- 挙動を観測する側は `BattleManager` の C# `event`（`OnDamageTaken`, `OnUnitDefeated`, `OnBattleEnded`, `OnStatsEffectAdded` …）を購読する。View はここに繋ぐ
- 乱数は必ず `aContext.Rules.RandomProvider`、またはユニット自身の `ResolveRandom()` を経由する。バトルのロジック内で `UnityEngine.Random` を直接使わない

エントリポイントは `PPCore/Battle/Core/PPBattleRunner.cs`。バトルの組み立て方（プッシャーの読み込み → パーティ生成 → Rules 設定 → バトル開始 → View の Bind → プッシャーの開始）はこのファイルを参照するのが最短。

### データ定義（ScriptableObject）

マスターデータはすべて ScriptableObject。`CreateRuntimeUnit()` でランタイムインスタンスを生成し、生成物は `SourceDefinition` に定義アセットへの参照を保持する（定義の値を引くため、**この参照設定を省略しない**）。

- `UnitDefinition` → `PPUnitDefinition`（属性・キャスト時間・攻撃間隔・体の大きさ・攻撃範囲・範囲攻撃・移動速度・成長曲線・難易度の補正・生成コスト・撃破ボーナスを追加。難易度ポイントは手で入れず、`PPDifficultySettings`（`PPRuntimeSettings` の「難易度ポイントの計算」）が √(耐久 × 秒間の火力 × 範囲の分 × 距離の分 × 移動の分) で計算し、ユニットの補正（倍率）を掛ける。耐久は HP ÷ 基準の敵の攻撃力、火力は攻撃力 ÷ 攻撃 1 周の秒数（キャスト時間 + 攻撃間隔）、範囲の分は範囲攻撃なら 1 + 攻撃範囲の長さ(終わり − 始まり)÷ 重み（上限あり。単体は 1）、距離の分は 1 + 攻撃範囲の長さ ÷ 重み、移動の分は 1 + 移動速度 ÷ 重み。`CreateRuntimeUnit(int aLevel)` でレベル成長。成長曲線の最後のキーより上のレベルは、最後の 2 キーを結ぶ直線の傾きで延びる（傾きが負なら横ばい。`EvaluateGrowthRate`）。レベルの上限は敵のレベル割り振りの 999（`PPWaveLevelAllocator.MaxLevel`）だけ）
- `PPEffectDefinition`（状態異常・バフデバフ。振る舞いのリストで組み立てる）
- `PPDropItemDefinition`（敵を倒したときに台へ落ちてくるアイテム。1 アセットが 1 つのアイテム。種類 `PPDropItemKind` はユニットアイテムとバフアイテム。バフアイテムは効果（`PPBuffKind`。押し出し板の速度・コインの回復・ゲージの加算・撃破ボーナスコイン）・効果の秒数・強さ(%。100 で変化なし、200 で 2 倍)・表示用のアイコンと、台に出す物の見た目と物理（`PPDropItemBody`。メッシュ・マテリアル・大きさ・当たり判定のメッシュ・物理素材・質量・減衰・最高速度・衝突の検出）を持ち、値はこのアセットで調整する。実データは `Assets/GameData/DropItem/PDI_Buff_*`）。ユニット定義の撃破ボーナスは「ボーナスコインの枚数(Lv1)」とその成長曲線（枚数は能力値と同じく Lv1 の枚数 × 曲線の倍率を四捨五入。`EvaluateBonusCoinCount(int aLevel)`）と「ドロップの一覧」（`PPDropEntry`。ドロップ定義と確率 0〜1。レベルでは変わらない）
- パーティは定義アセットを持たず、`PPPartyMemberEntry`（ユニットとレベル）の一覧をマップ定義の初期パーティ・`PPBattleRunner` の味方パーティに直接並べる。最大 `PPPartyFactory.MaxMembers` = 10 体で、マップの編成も同じ 10 枠
- `PPUnitVisualDefinition`、マップの定義（`PPMapDefinition`）、ステージ選択に並べるマップの一覧（`PPMapListDefinition`）
- `PPBattleDefinition` はバトル定義（1 回のバトルの中身。ウェーブ・敵拠点・道の長さ。エリートかどうかは持たず、置いたマスの種類で決まる）。マップ定義の階層のイベント（通常戦・エリート）とボスに割り当てる。マップ定義は階層（`PPMapFloor`）の一覧を持ち、並べた数が階層の数になる。階層ごとに「難易度(通常戦)」「難易度(エリート)」「決め方（`PPMapFloorPickMode`。重みで引く = 通常戦以外はすぐ前のマス・左隣・次の階層の全マス固定と同じ種類にしない、合わなければ通常戦から引く / 全マス固定 = 制限なしで引く / 全マス固定(1 マスに集める) = 制限なしで引き、その階層を中央の列の 1 マスにしてすべての経路をそこへ集める）」「イベント（`PPMapFloorEvent`。種類・バトル定義・重み）」「拠点HP倍率（通常戦・エリートそれぞれの最小〜最大。既定 1〜1）」を持ち、マップ生成（`PPMapGenerator`）はこれだけでマスの種類とバトル定義を決める。マップエディタで直す。名前は Map（マップの周回。`PPMapDefinition`・`PPMapProgress`・`PPMapRunner`・マスのイベント `IPPMapEvent` など）> Battle（1 回のバトル）> Stage（ユニットが戦う場所。道・拠点・背景。`PPStageUnitView` など）の段階で付ける。画面をまたいで使う一覧・札の部品は `PPMenuListBase`・`PPUnitCard` など
- `PPCatalogAsset<T>` 派生（`PPUnitCatalog` 等）が ID → アセットの解決を担う。ID 重複は `Debug.LogError` で検出される

`CreateAssetMenu` の menuName は **`Project-Pudding/<カテゴリ>/<型名>`** で統一（`Definition` / `Effect` / `Catalog` / `Battle` / `Settings`）。

### 属性とリソース

- `PPTypeAttribute`: `Normal / Fire / Water / Earth / Shine / Dark`（`TypeCount = 6`、`Normal` は無属性で相性判定では常に等倍 = `BaseIndex`）
- 属性相性（火 → 土 → 水 → 火 の三すくみ、光 ⇔ 闇）は `PPAttributeAffinity`、倍率は `PPBattleRules` が持つ
- プッシャーがコインの落下を知らせる口は `PPPusherDropZone` の `OnCoinDropped`（落ちたコイン）と、`IPPCoinGainNotifier` の `OnCoinGained`（属性と枚数。今はバトル側で購読していない）。**物理側とバトル側を直接結合させず、間に橋渡しの型を挟む**
- 橋渡しは `PPCoinUnitBridge`。コインはどれも同じで中身を持たない。落下口に落ちたコイン 1 枚を分配先（`PPCoinDistribution`。パーティの順に空き枠を飛ばして並べた枠ごとのゲージ）へ 1 入れ、ゲージがユニットの「生成コスト」（`PPUnitDefinition.SpawnCost`。1 体生むのに要る枚数）に達したら、その枠のユニットをパーティのレベルで味方拠点の近くに生み出してゲージを 0 に戻す。分配先は画面左の帯に 1 列で並べ、上下の入力で列の中を、左右の入力で列を切り替えて選ぶ（既定はキーボードの矢印・パッドの十字キー。入力アクション Battle マップの `DistributeUp` / `DistributeDown` / `DistributeLeft` / `DistributeRight`）。並びはバランスから順に左の列を上から埋め（左の列の一番下は所持コイン。`PPCoinDistribution.SingleColumnRows` = 12 段で編成の最大 10 枠がすべて左の列に入り、空の右の列は隠す）。上下は列の端で反対の端へ回り、左右は同じ段へ移る（移り先が短ければその列の一番下、空なら動かない）。上下は押し続けると一定の間隔で動き続け（左右は押すたびに 1 回だけ列を移る）、メニューを開いている間は動かない。一番上の「バランス」は先頭の枠から 1 枚ずつ順番に入れる（最後の次は先頭。ユニットを選んでから戻すと続きから）。バトルの始まりはマップの編成で決めた「開始時の供給先」、無ければ（マップを通さないバトルも）バランス。敵ユニット（拠点は除く）を倒すと、そのユニットのレベルのボーナスコインを必ず、ドロップの一覧を行ごとに別々の確率で、`PPCoinDispenser.QueueBonus` で台へ落とす（所持コインは使わない。乱数はバトルのルールの乱数。決着の後は出さない）。ボーナスコインは投入位置の線（`PPCoinDropLine.InsertLine`）から、ユニットアイテムは動かない床の上のアイテム用の線（`PPCoinDropLine.ItemFloor`。台のプレハブの `ItemDropPointLeft` / `ItemDropPointRight`）から落とす。バフアイテムも同じアイテム用の線から落とす。落とす線の決まりは `PPCoinUnitBridge.ResolveDropLine` の 1 か所。ユニットアイテムの絵のユニットは、編成の生成コストの逆数の比で出るときに選ぶ（`PPCoinDistribution.PickByInverseCost`）。コインの `PPCoinItem` が絵とコインの色を持ち、落下口に落ちたら分配のゲージに数えずに絵のユニットをパーティのレベルで生む。置き場へ戻る（非表示になる）ときに中身を外す。バフアイテムは置き場のコインを使わず、ドロップ定義の見た目と物理で物体（`PPDropItemObject`。タグ Coin）を作って `PPCoinDispenser.QueueItem` で落とし、落下口に落ちたら（決着の前なら）効果を始め、台の外の領域に落ちたら効果なく消える。効果中のバフは `PPCoinUnitBridge.Buffs`（`PPBuffEffects`。種類ごとに 1 つ。同じ種類を重ねると残り時間に秒数を足し、強さは強いほう。違う種類は同時に効く）が持ち、残り時間は timeScale に従う時間で減る（メニュー中は減らない）。決着で全部消す。押し出し板の速度は橋渡しの「押し出し板」に入れた `PPPusherPlate.SpeedRatio`、コインの回復は `PPCoinDispenser.RecoverSpeedRatio` へ当て、ゲージの加算はコイン 1 枚で入れる量に掛け（1 に満たない端数は次のコインへ持ち越す。生成コストを超えた分は次のゲージへ持ち越し、何体分でも生む）、撃破ボーナスコインは枚数に掛けて四捨五入する。効果中のバフは `PPBuffListView`（行は `PPBuffItemView`。プレハブ `PR_BuffList` / `PR_BuffListItem`）が、プッシャーの左下（左の帯のすぐ右）にアイコン（`Assets/Texture/BattleUI/T_BuffIcon_*`）と残り秒数(半透明の下地つき)だけを効果の始まった順に左から横一列に並べ、枠や背景は出さず、効果が無い間は隠す。画面左の表示は `PPCoinDistributionView`（所持コイン・バランス・ユニットごとの枚数 / 生成コストとゲージ。選択中は金色、バランスで次に入る枠は水色の枠で囲む）。編成にコストの上限は無く、10 枠だけ

### プッシャー

`Assets/Prefab/Pusher/PR_PusherField.prefab` が一式（本体 `PR_CoinPusher`・落下検出・コイン投入）。シーンに 1 つ置く。

- `PPPusherPlate` … 押し出し板。奥の台の下から手前へ出入りして、床のコインを押し出す。1 往復のうちの位置を速さの倍率（`SpeedRatio`）を掛けて積むため、途中で速さが変わっても位置が飛ばない
- `PPPusherDropZone` … 落下検出。床の端を越えたコインを拾って通知する。通知しない設定のものは、台の外へ出たものを消すだけ
- `PPCoinDispenser` … コインの投入。狙いの左右（既定はキーボードが A/D、パッドが左スティックの左右と LB/RB）でカーソルを動かし、投入（既定はスペース / パッドの South。メニューの決定と同じボタンのため、メニューを閉じた直後のフレームは落とさない）で落とす。所持コインは一定時間ごとに上限まで回復する（落ちたコインは戻らない。回復の速さの倍率 `RecoverSpeedRatio` は残り秒数の減り方に掛ける）。敵の撃破ボーナスは所持コインを使わず、重なって弾け飛ばないよう間隔（既定 0.08 秒）を空けて 1 枚ずつ、指定された線（投入位置の線、またはアイテム用の線。アイテム用の点が未設定なら投入位置の線へ戻して警告を 1 回出す）の上のランダムな位置から落とす。選択中は両方の線をシーンビューに描く
- `PPCoinPool` … コインの置き場（シーンに 1 つ）。読み込み時に既定 2000 枚を非表示で作り、表示を切り替えて使い回す。足りなければ追加で作る
- `PPPusherField` / `PPPusherLoader` … 読み込みの流れ。`PPBattleRunner` が `PPPusherLoader` の読み込み（ロード画面・置き場の生成・開始時のコインの配置）を待ってからバトルを組み立て、最後に各 `PPPusherField` を開始する（落下口のストッパーを外し、押し出し板・投入・回復を動かす）

### UI・入力

- バトル中のメニューは `PPBattlePauseMenuView`。開いている間はバトル専用の時計（`BattleContext.Clock`）を止める。設定画面は `PPInputConfigMenuView`（サウンド・キー設定のタブ）
- キー設定で変えられる操作と既定の割り当ては `PPInputBindingStore` / `PPDefaultKeyConfigDefinition` が持つ。投入位置の左右（`DropLeft` / `DropRight`）と分配先の選択は個別には変えられず、キーボードだけゲーム操作の「投入と供給先のキー」で入れ替えられる（既定は投入位置 A/D・分配先 矢印、入れ替えると投入位置 左右の矢印・分配先 WASD。パッドは投入位置が左スティックと LB/RB、分配先が十字キーで入れ替えはない。この PC の PlayerPrefs に保存し、「既定に戻す」で戻る）。ゲーム操作には矢印・WASD・LB/RB・十字キーを割り当てられず、以前の保存に残っていても読み込まない
- マップのメニュー（`PPMapMenuView`。Esc / Start）とバトル中のメニューは、つづける・設定・リタイア・タイトルへ・ゲーム終了を持つ。リタイアはステージの進行を捨て、タイトルへは捨てずにタイトルへ戻る。リタイア・タイトルへ・ゲーム終了は確認のダイアログ（`PPConfirmDialogView`。はい / いいえ）を出す。タイトルのメニューは、はじめから・つづきから・設定・ゲーム終了。3 つのメニューの見た目（幕・帯・タイトル・選択肢の枠）は共通プレハブ `PR_MenuFrame` を入れ子で使う
- マップでは、編成画面を Tab / パッドの North で開閉する（入力アクション Battle マップの `OpenFormation`。キー設定の対象外）。Esc / Start のメニューには編成を載せない。編成画面の配置（5 列 × 2 段。札は `PR_FormationSlotCard`）の札で F / パッドの RB（`SetStartUnit`。キー設定の対象外）を押すと、そのユニットを開始時の供給先にする（もう一度押すと外す。印はユニットについていき、編成から外すと消える。`PPMapProgress.StartUnit`）
- バトル画面は画面の上側に出す。`PPBattleField`（1 本道。左端が味方拠点、右端が敵拠点）を `PPBattleCameraController` が真横から遠近なしで映し、右クリックドラッグ・右スティック左右で横スクロール、ホイール・右スティック上下でズームする（割り当ては固定でキー設定の対象外）。画面の左右は UI の帯（供給先・敵一覧・バージョン表示を置く不透明なパネル）で、プッシャーとバトルの 2 つのカメラは帯の間だけを描き、プッシャーの上側にバトル画面を重ねる。帯の幅（既定は片側 0.1175 = Canvas の 94 単位）は `PPBattleLayout`（シーンの `BattleLayout`）が持ち、Play 中に 2 つのカメラの描く範囲の横・帯のパネル・帯に置く UI の横位置へ当てる。プッシャーのカメラの縦の視野角は、台の床の手前の角が描く範囲に余白つきで収まる最小の角度（下限 60°）を画面比から計算する（今のカメラの位置・傾きでは 16:9・16:10 とも下限の 60°）。カメラの位置・傾き（両シーンとも位置 (0, 10, -33)・傾き 11°）は動かさない
- Editor では、Play 中のバトルの道に味方拠点からの距離の目盛りと、拠点の判定の線（相手が攻撃の距離を測る線。`PPBattleFieldState.GetStopLine()`）を `PPBattleFieldRuler`（`#if UNITY_EDITOR`。シーンに何も置かない）が重ねる。表示と間隔（既定 10）はバトルエディタの「テストの設定」の「道の目盛り」で変え、この PC だけ（EditorPrefs）に残す
- 道の長さ（拠点間の距離）はバトル定義の「道の長さ」で決まる。バトルの始まりに `PPBattleRunner` が `PPBattleField.SetLength()` を呼び、地面の幅・拠点の目印の位置・カメラの開始位置も合わせる
- 拠点の HP バーは `PPBattleBaseView`（拠点の真上）。決着の結果画面は `PPBattleResultView` で、マップを通さずに Play したときも出す
- ランの進行とは別に、プレイをまたいで残すユーザーデータ（`PPUserData`。今は閲覧済みのユニット。図鑑などの項目はユニットごとの記録 `PPUnitRecord` に足す）を `PPUserDataStore` がファイル `<persistentDataPath>/Save/<セーブ名>/user.json` に保存する。最初に使われたときに読み、記録が増えたときに書く（一時ファイルに書いてから置き換える。読めないファイルは `.broken` を付けて残し、空のデータで続ける）。ビルドは常にセーブ「Default」、Editor の Play はセーブデータのウィンドウで選んだセーブ（既定は「Editor」。ビルドのセーブを汚さない）を使う。音量・キー設定は今も PlayerPrefs
- 閲覧済みのユニットは、`PPBattleRunner` がバトル開始時に編成の味方をまとめて、敵は道に出たとき（`BattleManager.OnFieldUnitSpawned` の敵側。拠点は来ない）に `PPUserDataStore.MarkUnitsSeen` で記録する（マップの編成画面やタイトルでは記録しない）。画面右の帯の上端には、そのバトルで出てくる敵の種類（`PPBattleRunner.EnemyUnits` の順。レベルは `WaveRunner.Levels`）を `PPEnemyRosterView`（行は `PPEnemyRosterItemView`。プレハブ `PR_EnemyRoster` / `PR_EnemyRosterItem`）がアイコンとレベルで縦に並べる。未閲覧はアイコンを黒いシルエットにし（レベルは出す）、アイコンの無いユニットは「?」を出す。`PPUserDataStore.OnChanged` を出ている間だけ購読し、閲覧済みが増えるとその場でシルエットが外れる。`PPBattleRunner` の「敵の一覧」が未設定なら出さず、敵の種類が無いバトル（バトル定義が無いなど）では隠す。1 列で、16:9 で収まるのは 11 種類まで（右の帯の下端はバージョン表示）で、それより多いと下にはみ出す
- View 側は `PPStageUnitViewBinder` が `BattleUnit` ↔ `PPStageUnitView` を対応付ける。重なったときの前後は `PPUnitVisualDefinition` のレイヤー優先度と出た順で決まる

### エディタ拡張

- `LabelAttribute` … インスペクタ表示名を日本語化。属性と `PropertyDrawer` は `Assets/Scripts/AttributeUtility/` 配下
- `EditConditionAttribute` … UE5 の EditCondition/EditConditionHides 相当の条件付き表示
- `CustomConsoleLog` + `Window > Custom Console` … タグ・拡張ログレベル（Verbose/Critical）・送信元オブジェクト付きログ。バトルのトレースはこれを使う
- `Window > Recent Assets` … 最近開いたアセット履歴
- `Window > Project-Pudding > マップエディタ`(マップ定義のインスペクタの「マップエディタで開く」でも開く)… マップ定義 1 つ分の階層とボスを直す(`PPMapEditorWindow`。IMGUI)。左に階層の一覧(目標難易度(通常 / エリート)・拠点HP倍率(通常 / エリート)・イベントと設定の確率・マスの種類の割合・難易度の平均。1 階層 1 行)、右に選んだ階層の目標難易度(通常戦・エリート。各バトル定義の、その階層・種類で出る敵の Lv1 の難易度を横に出す)・拠点HP倍率(通常戦・エリートの最小〜最大。各バトル定義の、倍率を掛けて丸めた拠点 HP の範囲を横に出す。最小 > 最大・下限未満・HP が下限に張り付くものは気になる点に出す)・決め方・イベントの表(種類・バトル定義・重み・確率)と、「重みを正規化(合計 100)」「上の階層をコピー」「下の階層をコピー」(決め方とイベントを写す。目標難易度は写さない)・階層のコピーの作成・上下との入れ替え・削除。上の帯で、階層の範囲の目標難易度(通常戦・エリート)を 1 階層ごとに +n で埋める。ボスの欄では、ボスのウェーブの敵の種類(ボスの段の深さで出るもの)ごとのレベルを手で決める(「バトルエディタ」で開く。イベントの行の「B」も同じ)。集計の難易度は、レベルを決めた後の値。Undo はアセット編集と同じ。「マップを作って集計」で、ゲームと同じ `PPMapGenerator.Generate`(誤りをコンソールに出さずに集める使い方)で何度もマップを作った実測(括弧の中の割合・1 マップあたりの数・経路で戦う回数・同じバトル定義の続き・敵ユニット別に出会う回数。難易度と出会う敵は、マスの階層・種類で出るものだけを数える)を並べる(`PPEncounterSimulator`)。気になる点(引けるイベントの無い階層・バトル定義の無いバトルのイベント・このマップで出る階層・種類では層の深さ・エリート戦の分岐でたどり着かないスポーン・階層・種類によっては敵が出ないバトル・Lv1 で目標難易度を超えるバトルなど)も出す。上の帯の「パーティ」で、マップをプレイするときのパーティ(ユニットとレベル。この PC の EditorPrefs に保存し、空ならマップ定義の初期パーティ)を並べ、「▶ マップをプレイ」でそのマップ定義とパーティの S_Map を Play する(SessionState で渡し、`PPMapRunner` が `PPMapPlayLauncher` から受け取る)。マップ定義のインスペクタには階層とボスを出さない
- `Window > Project-Pudding > バトルエディタ`(バトル定義のインスペクタの「バトルエディタで開く」、マップエディタの「B」「バトルエディタ」でも開く)… バトル定義のウェーブ・敵拠点・道の長さと、全バトル共通の味方拠点を編集し、開いているバトル定義をテストで遊ぶ(`PPBattleEditorWindow`。UI Toolkit の窓に、ノード図は GraphView(`PPWaveGraphView`・ノードは `PPWaveNodeView`)、ほかの欄は IMGUI)。上から、ツールバー(対象・「出し始めたノードを追う」・ノードの追加(「+ 分岐」「+ 待機」「+ スポーン」)・「全体を表示」・目安(敵の数・所要秒数・無限・誤りの数。テストの設定の深さ・エリート戦(Play 中は戦っているバトル)で開始からたどれるものだけを数える))、常に出す「バトル設定」の帯(このバトルの敵拠点の HP と道の長さ・全バトル共通の味方拠点の HP = `PPRuntimeSettings`)、テストの帯(深さ・エリート戦・目標難易度・拠点HP倍率・味方の数・「設定」・「▶ テスト開始」/「■ 停止」。`PPBattleTestGUI`)を並べる。中央は左右に分けられ、左にノード図、右に「ノード」(選んだノードの中身。`PPWaveNodeEditorGUI`)と「テストの設定」(味方パーティ・バトルのシーン・道の目盛り)のタブ。ノード図では、右クリックか Space でノードを足し、出口から入口へドラッグして線をつなぎ、Delete で消し(開始ノードは消せない)、Ctrl+D で複製する(線と全滅の対象は複製どうしでつなぎ直す)。ノードの位置もアセットに残す。右の欄では、スポーンは出す敵の表と「一度きり」、分岐と待機は条件(`PPWaveConditionEditorGUI`。全体の文・組ごとの枠(「+ かつ」で組に足す・「組を消す」)・組の間の「または」・「+ または(組を足す)」と、行ごとの「否定」ボタン。そのノードに置けない種類は「(使えない)」と出す)を編集し、下に出口ごとの線(先の付け替え・外す・「+ つなぐ」)を出す。編集の操作は `PPWaveGraphEditing` にまとめ、ノード図と右の欄で 1 つの SerializedObject を共有する。Undo と保存は通常のアセット編集と同じ(味方拠点は PPRuntimeSettings のアセットの編集)。テストの設定の深さ・エリート戦で分岐の結果が決まり、使われない流れのノードと線は灰色にする。誤りは `PPWaveDefinition.Validate` の結果を下の一覧(帯の「誤り」で出し入れ。押すとそのノードを選ぶ)とノードの印で出し、開いている間はそのバトル定義の警告をコンソールに出さない。Play 中は編集できず(バトル設定の帯も表示だけ)、戦っているバトル定義のウェーブの実行中の様子を重ねる(`PPWaveRuntimeGUI`。バトルが始まると対象を戦っているバトル定義へ切り替える)。バトルの帯(バトル定義・始まり方・時刻・決着・道の長さ・層の深さ・エリート戦か・難易度と目標・敵の種類ごとのレベル・両拠点の HP の今 / 最大(割合))、ノードに状態の色と言葉(灰 = まだ、黄 = 待機中、緑 = 実行中、青 = 完了済み。一度きりを使い終えたスポーンは薄くする)、右の欄に実行の様子・出す敵の表の「今の回」・条件の組の成り立ちと行の今の値、下の段に履歴(新しい順。押すとそのノードを選ぶ)を出し、たどり着かない流れはそのバトルの深さ・エリート戦で灰色にする。帯の「出し始めたノードを追う」を入れると、スポーンが出し始めるたびにそのノードを選ぶ。描き直しは約 10 回/秒。バトル定義のインスペクタにはウェーブの生の一覧を出さない
- `Window > Project-Pudding > セーブデータ` … Editor の Play で使うセーブ（ユーザーデータ）と「書き込まない」（読み込みだけ。記録はその Play の間メモリ上だけ）を選ぶ（`PPSaveDataWindow`。この PC の EditorPrefs に保存し、次の Play から効く）。セーブの一覧、空のセーブの作成・見ているセーブの複製・削除（確認あり）・フォルダを開く、中身（閲覧済みのユニット）の表示と「閲覧済みを消す」（確認あり。開発用）を持つ。検証用のセーブ「Verify」を作ってそれで Play すると、ビルド用（Default）と Editor の既定のセーブに触らずに確かめられる

## コーディング規約

既存コードから読み取れる規約。**新規ファイルもこれに合わせること。**

**ファイルヘッダ**（全 `PPCore` ファイルに付与）:

```csharp
/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file <FileName>.cs
 * @author UserName
 * @date YYYY/MM/DD
 * @brief <日本語1行説明>
 * =====================================*/
```

`Copyright` はプロジェクトの権利表記に合わせる（本プロジェクトは `WabisabiAndons`）。`@author` の `UserName` はそのファイルを新規作成した人の名前に置き換える。

**命名**

| 対象 | 規則 | 例 |
|---|---|---|
| private / protected フィールド | `m` プレフィックス + PascalCase | `mProfile`, `mBattleManager` |
| メソッド引数 | `a` プレフィックス + PascalCase | `aContext`, `aUnit`, `aTargets` |
| public プロパティ / メソッド | PascalCase | `ResourcePool`, `PlanActions` |
| PPCore の型 | `PP` プレフィックス必須（`BattleManager` など一部の既存型を除く） | `PPBattleUnit`, `PPSkillCommand` |
| ローカル変数 | camelCase | `snap`, `candidates` |

- `Label` / `InspectorName` の表示文字列は **日本語**
- `[SerializeField] private` + `[Label("表示名")]` をセットで書く。インスペクタに素の英語フィールド名を出さない
- 日本語表示文字列は再利用されるものを `PPBattleUtilityDefinition` / `PPTypeAttributeDefinition` の `const` に集約している。ロール名・属性名はハードコードせずこの定数を使う
- **コメントは 1〜2 行にまとめる**。何をするか・なぜそうするかの要点だけを書き、引数や戻り値の列挙、変更・移行の経緯は書かない
- 拡張ポイントは `virtual` / `protected` を積極的に付ける（`BattleManager` の各メソッド、AI のスコア計算群）
- switch 式・`??=`・パターンマッチなど C# 9+ の記法を通常どおり使ってよい

**メンバーの並び順**

- 変数（定数・フィールド・プロパティ・イベント）を先に、関数を後に置く。入れ子の型は先頭の `/* 内部型 */` に置く
- 変数も関数もカテゴリごとにまとめ、`/* カテゴリ名 */` で区切る。カテゴリ内は public → internal → protected → private の順
- `/* */` はカテゴリの区切り専用。型・変数・関数の説明と、関数本体の中のコメントは `//`
- static な変数は `/* static 変数 */` として、定数の次（インスタンスの変数より前）に置く
- public / internal の static 関数は `/* static 関数 */` として関数の先頭に置く。private の static 関数は `/* ヘルパー */` に置く
- コンストラクタは static 関数の次のカテゴリ `/* 生成 */` に置く
- static クラスは全メンバーが static のため、上の 2 つの区分は使わず通常のカテゴリで分ける
- 特定のカテゴリに属さない汎用の補助関数は `/* ヘルパー */` として末尾にまとめる。あるカテゴリ専用の private 関数はそのカテゴリの末尾に置く
- インスペクタに出るフィールドは `/* インスペクタ設定 */` にまとめ、アクセス順ではなく現在の並び（`[Header]` の区分）を保つ
- カテゴリ名は型の内容に合わせて付ける。特に合う名前が無ければ次の語彙を使う
  - 変数: `定数` / `static 変数` / `インスペクタ設定` / `状態` / `プロパティ` / `イベント`
  - 関数: `static 関数` / `生成` / `Unity イベント` / `初期化・接続` / `操作` / `評価・判定` / `問い合わせ` / `表示` / `描画` / `説明文` / `イベントハンドラ` / `ヘルパー`
- メンバーが 3 つ以下、またはカテゴリが 1 つしかない型は区切りを省く
- static フィールドの初期化子が他の static フィールドを参照する場合は、参照先を先に置く（C# は記述順に初期化する）

## ログ運用

バトル/AI のトレースなど詳細なログを出す場合は `CustomConsoleLog`（`Assets/Scripts/CustomConsole/CustomConsoleLog.cs`）経由で出力し、`Window > Custom Console` でのタグ・レベルによる絞り込みを効かせる。**本節のルールは新規に書くログ出力コードに適用する。既存の `Debug.Log` / `Debug.LogError` 呼び出し（プッシャー系プロトタイプ含む）の置き換えは対象外**とし、「既知の課題・注意点」の運用方針（触る必要が生じたときに対処する）に準ずる。

- タグには機能領域を表す**大分類のみ**を指定する（サブタグ・階層構造は用いない）。バトル進行・パーティ AI・UI・入力など、本ファイルのアーキテクチャ節に登場する機能領域に対応する名前を付ける。大分類の正式な一覧は定めない
- 検証・デバッグ用の一時的なログは、大分類タグの末尾にアンダースコア区切りで `_Verify` を付けて区別する（例: `CustomConsoleLog.Verbose("Battle_Verify", $"...")`）
- ログレベル（`Verbose` / `Log` / `Warning` / `Error` / `Critical`）はタグ運用と独立した軸であり、状況に応じて自由に選択してよい
- ログメッセージの言語は日本語・英語どちらでもよい（既存の `BattleManager` のバトルログは英語）
- バトルログ（攻撃・ダメージごとのログ）は、`PPBattleRunner` の「バトルのログを出す」を入れたときだけ出す。ユニットが多いと当たるたびの出力で重くなるため、既定は出さない

## Unity 固有の注意点

- **`.meta` ファイルは必ずコミットする**。ファイル追加・移動・削除時に対応する `.meta` の追随を忘れない
- `.gitattributes` は Unity 公式テンプレート準拠。`*.unity` / `*.asset` / `*.prefab` は `unityyamlmerge`、モデル・音声・画像は Git LFS 対象
- シーンとプレハブは YAML マージが必要なため、**手動で競合解決しない**。競合したら片方を採用するかエディタで作業をやり直す
- `Editor/` フォルダ配下のみが Editor アセンブリ。ランタイムスクリプトから `UnityEditor` を参照する場合は `#if UNITY_EDITOR` で囲む
- ScriptableObject のフィールド名を変更するとシリアライズ済みアセットの値が失われる。`[FormerlySerializedAs]` を使うか、既存アセットの再設定を明示する

## Git 運用

- デフォルトブランチ: `main`。直 push せず PR 経由でマージする
- ブランチ名: `feat/<領域>/<機能名>_<連番>` / `fix/<領域>/<機能名>_<連番>`（例 `feat/Battle/PartyAI_03`, `fix/Utility/RecentAssetWindowFix_01`）
- コミットメッセージ: `feat : <概要>` / `fix : <概要>`（コロンの前後にスペース）。概要は英語の機能名または日本語のどちらでもよい
- AI エージェントは指定されたブランチ上で作業し、そのブランチへ push する
- **`Assets/Fonts/NotoSansJP/NotoSansJP SDF.asset` の変更はコミットしない**。使う文字を実行時に追加する設定のため、Play するたびに表示した文字と文字の画像が書き込まれる。コミット前に差分にあれば `git checkout -- "Assets/Fonts/NotoSansJP/NotoSansJP SDF.asset"` で戻す（表示には影響しない）。フォント自体を意図して更新するときだけ例外とする

## 既知の課題・注意点

作業中に遭遇し得る、既存の未整理箇所。**ついでに直すのではなく、触る必要が生じたときに対処する。**

- `Assets/Scenes/Prototype/` 配下のシーンと、それが使う `Assets/Scripts/*.cs` 直下の旧プッシャーは変更しない。旧コードは命名規約・ヘッダコメント規約の対象外で、namespace も持たない。Prototype のシーンが使っていた旧ランナー（`SamplePusherBattleRunner`）とコインの橋渡しは撤去し、シーンからもそのコンポーネントを外したため、バトルは動かない
- 物理は一定間隔（FixedUpdate、0.02 秒）で進める設定にしている。描画ごとに進める設定へ戻すと、処理が一瞬止まったときにプッシャーのコインが弾け飛ぶ
- `PP` プレフィックスを持たない型の改名と、基底・派生ペアの 1 クラス化は未着手（「PPCore の構成」節を参照）
- 本ファイルの「データ定義」「属性とリソース」「エディタ拡張」節には、現在のコードと合わない記述が残っている。該当領域を触るときはコードを正とする
