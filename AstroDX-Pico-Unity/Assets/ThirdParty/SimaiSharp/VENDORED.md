# SimaiSharp (vendored)

Official upstream: https://github.com/reflektone-games/SimaiSharp

- Pinned commit: `9fe61f0560a7ea7ca6d3765ee4a023b4493c8b2a` ("bugfix: Reset stream position when reading kv-pairs or doing single lookups from SimaiFile", 2024-10-12)
- License taken from upstream commit `5ef06f91ffdcc77d494baba46d2df4c8d67ca1d6` ("project: Add license"), which changes no library source relative to the pinned commit (`git diff 9fe61f0 5ef06f9 -- SimaiSharp/` is empty).
- Every vendored `.cs` file under `src/` is byte-identical to its blob at the pinned commit except:
  - `src/Internal/SyntacticAnalysis/Serializer.cs` removed (nothing here serializes charts; keeps the player trim).
  - `src/SimaiConvert.cs`: the `Serialize` entry point removed for the same reason (it was the only reference to the serializer), together with the `System.IO` / `System.Text` imports that only it used.

Excluded on purpose: upstream tests (`SimaiSharp.Tests/`) and test chart resources are NOT vendored, per the reconstruction contract (no upstream test/chart content in the player).

Upstream targets netstandard2.1 / C# 9 with `AllowUnsafeBlocks` enabled and zero package dependencies; the Unity asmdef here mirrors that (`noEngineReferences`, `allowUnsafeCode`).
