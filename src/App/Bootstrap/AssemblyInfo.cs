using System.Reflection;
using System.Resources;
using System.Runtime.InteropServices;

#if METROLIST_DEV
[assembly: AssemblyTitle("Metrolist Dev")]
[assembly: AssemblyConfiguration("Development")]
#else
[assembly: AssemblyTitle("Metrolist")]
[assembly: AssemblyConfiguration("Production")]
#endif
[assembly: AssemblyDescription("Standalone Windows desktop music client")]
[assembly: AssemblyCompany("zerocritdamage")]
[assembly: AssemblyProduct("Metrolist Desktop")]
[assembly: AssemblyCopyright("Copyright (c) zerocritdamage")]
[assembly: ComVisible(false)]
[assembly: NeutralResourcesLanguage("en-US")]
[assembly: AssemblyVersion("2.1.0.0")]
[assembly: AssemblyFileVersion("2.1.0.0")]
[assembly: AssemblyInformationalVersion("2.1.0")]
