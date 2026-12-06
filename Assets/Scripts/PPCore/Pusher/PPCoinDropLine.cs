/* =====================================
 * Copyright WabisabiAndons. All rights reserved.
 * @file PPCoinDropLine.cs
 * @author hqrse
 * @date 2026/12/02
 * @brief コインを落とす線の種類
 * =====================================*/

namespace PPCore
{
    // ボーナスのコインをどの線から落とすか。バトルの型を知らない物理側へ、落とす場所だけを中立に伝える
    public enum PPCoinDropLine
    {
        // 投入位置の線
        InsertLine,
        // 動かない床の上の線。ドロップアイテム用
        ItemFloor,
    }
}
