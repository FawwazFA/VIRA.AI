using Xunit;
namespace VIRA.Mobile.Tests.Health;
/// <summary>Tes yang memakai singleton global (gerbang drone, mode) tidak boleh berjalan paralel.</summary>
[CollectionDefinition("global-state", DisableParallelization = true)]
public class GlobalStateCollection { }
