using System;
using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Application states. Presentation and audio both observe this; transitions are issued only by
	///     AstroDXApp to keep a single source of truth.
	/// </summary>
	public enum AppPhase
	{
		Boot,
		Library,
		Loading,
		Playing,
		Paused,
		Results
	}

	/// <summary>
	///     Explicit phase machine for the app. No implicit transitions; every change goes through Set,
	///     which raises the event synchronously. Consumers (audio, renderer, menus) react in known order.
	/// </summary>
	public sealed class AppPhaseMachine
	{
		public event Action<AppPhase, AppPhase> Changed;

		public AppPhase Current { get; private set; } = AppPhase.Boot;

		public void Set(AppPhase next)
		{
			if (Current == next)
				return;

			var previous = Current;
			Current      = next;
			Changed?.Invoke(previous, next);
		}
	}
}
