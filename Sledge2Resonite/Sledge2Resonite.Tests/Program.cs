using Sledge2Resonite.Tests;

VmtTests.Register();
PathTests.Register();
TextureTests.Register();
TextureTests.RegisterLut();
MaterialTests.Register();
AtlasTests.Register();
AnimationProxyTests.Register();
return TestRunner.Run();
