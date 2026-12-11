using Xunit;

// Temporary file on the ci-fallo branch only: proves that a failing test stops CEMS CI.
public class CiGateTest
{
    [Fact]
    public void IntentionalFailure() => Assert.Equal(1, 2);
}
