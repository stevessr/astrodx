using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>Optional, licensed cabinet background loops. Never shares the chart clock source.</summary>
	public sealed class CabinetMusic
	{
		public const string MenuResource = "Cabinet_BgmMenu";
		public const string ResultsResource = "Cabinet_BgmResults";

		readonly AudioSource _source;
		readonly AudioClip _menu;
		readonly AudioClip _results;

		public CabinetMusic(AudioSource source)
		{
			_source = source;
			_source.playOnAwake = false;
			_source.loop = true;
			_source.spatialBlend = 0f;
			_menu = Resources.Load<AudioClip>(HitSoundPlayer.CabinetAudioResourceFolder + MenuResource);
			_results = Resources.Load<AudioClip>(HitSoundPlayer.CabinetAudioResourceFolder + ResultsResource);
		}

		public static string ResourceFor(bool cabinet, AppPhase phase, UiPanel panel) =>
			!cabinet ? null :
			phase == AppPhase.Results && panel == UiPanel.Results ? ResultsResource :
			phase == AppPhase.Library && (panel is UiPanel.Library or UiPanel.Difficulty or UiPanel.ArcadeBrowse)
				? MenuResource : null;

		public void Update(bool cabinet, AppPhase phase, UiPanel panel, float volume)
		{
			var clip = ResourceFor(cabinet, phase, panel) switch
			{
				MenuResource => _menu,
				ResultsResource => _results,
				_ => null
			};
			if (clip == null || volume <= 0.001f)
			{
				Stop();
				return;
			}
			_source.volume = Mathf.Clamp01(volume * 0.35f);
			if (_source.clip == clip) return;
			_source.Stop();
			_source.clip = clip;
			_source.Play();
		}

		public void Stop()
		{
			if (_source.clip == null) return;
			_source.Stop();
			_source.clip = null;
		}
	}
}
