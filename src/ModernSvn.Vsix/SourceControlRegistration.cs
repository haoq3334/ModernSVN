using System;
using Microsoft.VisualStudio.Shell;

namespace ModernSvn.Vsix
{
    // Registry layout follows the Microsoft source-control VSPackage specification.
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class SourceControlRegistrationAttribute : RegistrationAttribute
    {
        public override void Register(RegistrationContext context)
        {
            using (var provider = context.CreateKey("SourceControlProviders\\" + ModernSvnSccProvider.ProviderId))
            { provider.SetValue("", "ModernSVN"); provider.SetValue("Service", typeof(ModernSvnSccProvider).GUID.ToString("B")); }
            using (var name = context.CreateKey("SourceControlProviders\\" + ModernSvnSccProvider.ProviderId + "\\Name"))
            { name.SetValue("", "ModernSVN"); name.SetValue("Package", typeof(ModernSvnPackage).GUID.ToString("B")); }
        }
        public override void Unregister(RegistrationContext context) => context.RemoveKey("SourceControlProviders\\" + ModernSvnSccProvider.ProviderId);
    }
}
