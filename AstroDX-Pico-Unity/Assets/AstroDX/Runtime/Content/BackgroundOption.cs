namespace AstroDX.Runtime.Content
{
	public enum BackgroundKind
	{
		Default = 0,
		PicoScene = 1,
		Image = 2,
		BuiltIn = 3
	}

	/// <summary>One selectable background: the passthrough room, an installed PICO scene, or a 360° image.</summary>
	public sealed class BackgroundOption
	{
		public BackgroundKind Kind = BackgroundKind.Default;
		public string Label = string.Empty;
		public string Package = string.Empty;
		public string Tag = string.Empty;
		public string Path = string.Empty;
		public string BuiltInId = string.Empty;
		public bool IsSystem;

		public static BackgroundOption Default(string label) =>
			new() { Kind = BackgroundKind.Default, Label = label };

		public static BackgroundOption Scene(PicoSceneTheme theme) => new()
		{
			Kind = BackgroundKind.PicoScene,
			Label = theme.DisplayName,
			Package = theme.Package,
			Tag = theme.Tag,
			IsSystem = theme.IsSystem
		};

		public static BackgroundOption Image(string label, string path) =>
			new() { Kind = BackgroundKind.Image, Label = label, Path = path };

		/// <summary>An app-rendered procedural theme; rendered by this app, never by the headset OS.</summary>
		public static BackgroundOption BuiltIn(string label, string builtInId) =>
			new() { Kind = BackgroundKind.BuiltIn, Label = label, BuiltInId = builtInId };
	}
}
