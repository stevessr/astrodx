using UnityEngine;

namespace AstroDX.Runtime.Presentation
{
	/// <summary>
	///     Marks a world-space menu control that answers on contact instead of the double-tap
	///     confirmation. Used by the gameplay pause button so a fingertip touching it pauses immediately.
	/// </summary>
	public sealed class MenuInstantClick : MonoBehaviour
	{
		/// <summary>True when the control or any ancestor carries this marker.</summary>
		public static bool IsInstant(GameObject target)
		{
			if (target == null)
				return false;

			Transform current = target.transform;
			while (current != null)
			{
				if (current.GetComponent<MenuInstantClick>() != null)
					return true;
				current = current.parent;
			}

			return false;
		}
	}
}
