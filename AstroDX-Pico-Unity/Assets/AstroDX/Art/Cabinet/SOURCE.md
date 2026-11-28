# Cabinet model provenance

`Assets/AstroDX/Resources/Cabinet/DX Unity.fbx` and the materials/textures in this folder are taken
from the **MaiDXR** project by xiaopeng12138, an open-source (MIT) VR arcade simulator:

- Repository: https://github.com/xiaopeng12138/MaiDXR (commit `adcefdbd18992224dacdcba1e49781cb6e22046a`, `main`)
- Files imported: `Assets/Models/DX Unity.fbx`, `Assets/Materials/*.mat` (subset used by the cabinet),
  `Assets/Textures/{BodyP1Texture.png, BodyP2Texture.png, MaiDXRGroundPlate.png, MaiDXR_Idle.psd}`.
- MaiDXR's own disclaimer: *"This project is non-profit and some resources came from Internet!
  Although this is under the MIT license, do not use this in commercial/profitable scenarios!"* — the
  same non-commercial constraint applies here, consistent with this repository's release policy.

Local modifications:

- `Display` material mapping removed from `DX Unity.fbx.meta` (the referenced material does not exist
  in the MaiDXR repository). Camera and light import disabled (the model contains neither that we use).
- The model is placed by `AstroDX.Runtime.Presentation.CabinetVisual`, which hides the author's own
  "Touch Hitbox"/"Button Hitbox" helper volumes and aligns the P1 playfield panel with the game board.
