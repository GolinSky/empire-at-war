# Ship avoidance sandbox (N:ORCA trial)

- Scene: `ShipAvoidanceSandbox.unity`. Press Play, pick a scenario on the left panel.
- Library: moved to `Assets/ThirdParty/NOrca` (2026-12-11, plan Ship_Avoidance_NOrca L1); provenance and asmdef changes in its README.
- License: MIT in the source file headers of `orca` and `common`. `job-assist` has no license text and all three `LICENSE.md` files are empty → clear this with the author before shipping.
- Ship values in the scene were copied from the real `ShipData` assets (Tartan, Nebulon-B, Gladiator, ISD II, Chimaera) when the scene was built; they do not follow later balance changes.
- The ship motion here is a simple model (turn-rate and acceleration limits, forward flight only), not the battle route follower.
