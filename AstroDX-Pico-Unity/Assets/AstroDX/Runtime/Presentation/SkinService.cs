using System;
using AstroDX.Runtime;
using AstroDX.Runtime.Content;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Owns the currently loaded skin and resolves sprite/color lookups with procedural fallback.
	///     Created once per skin selection; disposed and recreated on change. Never loads on background
	///     threads (LoadedSkin.Load is main-thread per Content contract).
	/// </summary>
	public sealed class SkinService : IDisposable
	{
		LoadedSkin _skin;
		string     _skinName = string.Empty;
		string[]   _diagnostics = Array.Empty<string>();

		public string SkinName => _skinName;
		internal int Revision { get; private set; }
		public bool UsesDxNoteEffects => HitEffect != HitEffectStyle.Standard;
		public HitEffectStyle HitEffect { get; private set; }
		public string[] Diagnostics => _diagnostics;

		/// <summary>Loads a skin record, or null record for pure procedural presentation.</summary>
		public void Apply(SkinRecord record)
		{
			Revision++;
			DisposeSkin();

			if (record == null || (record.BuiltInId == null && string.IsNullOrEmpty(record.Directory)))
			{
				_skinName    = string.Empty;
				_diagnostics = Array.Empty<string>();
				return;
			}

			try
			{
				_skin        = record.BuiltInId != null ? SkinLoader.LoadPreset(record) : SkinLoader.Load(record);
				HitEffect = record.BuiltInId switch
				{
					"DXNoteEffects" or "GoldCircuit" => HitEffectStyle.Star,
					"PrismRush" => HitEffectStyle.Prism,
					"MidnightPulse" => HitEffectStyle.Pulse,
					_ => HitEffectStyle.Standard
				};
				_skinName    = string.IsNullOrEmpty(record.Name) ? System.IO.Path.GetFileName(record.Directory) : record.Name;
				_diagnostics = _skin?.Diagnostics ?? Array.Empty<string>();
			}
			catch (Exception e)
			{
				_skin        = null;
				_skinName    = record.Name ?? string.Empty;
				_diagnostics = new[] { "skin load failed: " + e.Message };
			}
		}

		public Sprite GetSprite(string key) => _skin?.GetSprite(key);

		public Color GetColor(string key, Color fallback) => _skin != null ? _skin.GetColor(key, fallback) : fallback;

		void DisposeSkin()
		{
			HitEffect = HitEffectStyle.Standard;
			_skin?.Dispose();
			_skin = null;
		}

		public void Dispose() => DisposeSkin();
	}
}
