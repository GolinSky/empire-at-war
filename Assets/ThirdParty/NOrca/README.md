# N:ORCA (vendored)

- Ship avoidance solver, driven only by `Battle/Navigation/Avoidance/ShipAvoidanceCoordinator.cs` (plan `TODOs/Features/Ship_Avoidance_NOrca`). No other game file names `Nebukam.*`.
- Source unchanged, copied 2026-12-11:
  - `com.nebukam.orca` commit `703ec43` (2024-07-30), `Runtime/` only
  - `com.nebukam.common` tag `0.1.7`, `Runtime/` + `Editor/`
  - `com.nebukam.job-assist` tag `1.1.6`, `Runtime/` only
- Left out of `com.nebukam.common`: `Static.cs`, `Singleton.cs`, `Pools/PrefabPool.cs`, `Pools/PoolablePrefab.cs` (unused by N:ORCA; hidden objects at Play start, `UnityEditor` in a player build).
- Changed: only the four `.asmdef` files. `defineConstraints` empty (player builds); `autoReferenced: true` on `Nebukam.ORCA`, `Nebukam.Common`, `Nebukam.JobAssist`. `Nebukam.Common.Editor` stays not auto-referenced; its code is `#if UNITY_EDITOR`.
- License: MIT in the source headers of `orca` and `common`; `job-assist` has no license text; all three `LICENSE.md` are empty. User decision 2026-12-11: treat as MIT.
- Trial: `Assets/Sandbox/ShipAvoidance`.
