using MICRForge.Core;
using MICRForge.Pcl;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class EngineApiTests
    {
        [Fact]
        public void StringAndTypedLibraryCallsProduceIdenticalPclBytes()
        {
            var engine = new MicrForgeEngine(new Pcl5eRenderer());
            var profile = new PrinterProfile { Id = "test", RasterDpi = 600 };
            const string data = "x:1000,y:2000,text:API";
            var typed = engine.Parse(data);

            var fromString = engine.RenderPcl(data, profile, null);
            var fromTyped = engine.RenderPcl(typed, profile, null);

            Assert.Equal(fromString, fromTyped);
            engine.Validate(typed, profile);
        }
    }
}
