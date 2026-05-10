using NINA.Astrometry;
using NINA.Sequencer.Container;

namespace WhenPlugin.When;

/// <summary>Marker interface — instructions that can stand in for a DSO target advertise themselves with this.</summary>
public interface IDSOTargetProxy
{
	InputTarget DSOProxyTarget();

	InputTarget FindTarget(ISequenceContainer c);
}
