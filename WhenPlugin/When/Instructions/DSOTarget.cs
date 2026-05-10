using NINA.Astrometry;
using NINA.Astrometry.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Utility;

namespace WhenPlugin.When;

/// <summary>Target proxy that sets the active DSO target via expression-driven coordinates.</summary>
public class DSOTarget
{
	public static InputTarget _FindTarget(ISequenceContainer parent)
	{
		ISequenceContainer rootContainer = (ISequenceContainer)ItemUtility.GetRootContainer(parent);
		if (rootContainer != null && rootContainer.Items.Count == 3)
		{
			return FindRunningItem((ISequenceContainer)rootContainer.Items[1]);
		}
		return RetrieveTarget(parent);
	}

	public static InputTarget FindTarget(ISequenceContainer parent)
	{
		InputTarget val = RetrieveTarget(parent);
		if (val != null)
		{
			return val;
		}
		ISequenceContainer rootContainer = (ISequenceContainer)ItemUtility.GetRootContainer(parent);
		if (rootContainer != null && rootContainer.Items.Count == 3)
		{
			return FindRunningItem((ISequenceContainer)rootContainer.Items[1]);
		}
		return null;
	}

	public static InputTarget RetrieveTarget(ISequenceContainer parent)
	{
		if (parent != null)
		{
			IDeepSkyObjectContainer val = (parent as IDeepSkyObjectContainer);
			if (val != null && val.Target != null && val.Target.InputCoordinates != null && val.Target.DeepSkyObject != null)
			{
				Coordinates coordinates = val.Target.InputCoordinates.Coordinates;
				if (coordinates != null && coordinates.RA == 0.0 && coordinates.Dec == 0.0)
				{
					IDeepSkyObject deepSkyObject = val.Target.DeepSkyObject;
					if (deepSkyObject != null && deepSkyObject.Coordinates.RA != 0.0 && deepSkyObject.Coordinates.Dec != 0.0)
					{
						val.Target.InputCoordinates.Coordinates = deepSkyObject.Coordinates;
						return val.Target;
					}
					return null;
				}
				return val.Target;
			}
			return RetrieveTarget(((IDroppable)parent).Parent);
		}
		return null;
	}

	public static InputTarget FindRunningItem(ISequenceContainer c)
	{
		if (c != null)
		{
			foreach (ISequenceItem item in c.Items)
			{
				if (!(item is ISequenceContainer) || ((int)((ISequenceEntity)item).Status != 1 && (int)((ISequenceEntity)item).Status != 0))
				{
					continue;
				}
				IDeepSkyObjectContainer val = (item as IDeepSkyObjectContainer);
				if (val != null)
				{
					return val.Target;
				}
				ISequenceContainer val2 = (item as ISequenceContainer);
				if (val2 == null)
				{
					continue;
				}
				foreach (ISequenceItem item2 in val2.Items)
				{
					if ((int)((ISequenceEntity)item2).Status != 1 && (int)((ISequenceEntity)item2).Status != 0)
					{
						continue;
					}
					IDeepSkyObjectContainer val3 = (item2 as IDeepSkyObjectContainer);
					if (val3 != null)
					{
						if (val3.Target.InputCoordinates != null && val3.Target.InputCoordinates.Coordinates != null)
						{
							if (val3.Target.InputCoordinates.Coordinates.RA != 0.0 || val3.Target.InputCoordinates.Coordinates.Dec != 0.0)
							{
								return val3.Target;
							}
							IDeepSkyObject deepSkyObject = val3.Target.DeepSkyObject;
							if (deepSkyObject != null && deepSkyObject.Coordinates.RA != 0.0 && deepSkyObject.Coordinates.Dec != 0.0)
							{
								val3.Target.InputCoordinates.Coordinates = deepSkyObject.Coordinates;
								return val3.Target;
							}
						}
						InputTarget val4 = FindRunningItem((ISequenceContainer)val3);
						if (val4 != null)
						{
							return val4;
						}
						continue;
					}
					ISequenceContainer val5 = (item2 as ISequenceContainer);
					if (val5 != null)
					{
						InputTarget val6 = FindRunningItem(val5);
						if (val6 != null)
						{
							return val6;
						}
					}
				}
			}
		}
		return null;
	}
}
