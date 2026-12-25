using System;
using System.Drawing;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using IisDark.Hook;

namespace Microsoft.Web.Management.Host.UserInterface
{
    public abstract class FakeColorTableBase
    {
        public abstract Color ContentBackgroundGradientBegin { get; }
        public abstract Color ContentBackgroundGradientEnd { get; }
    }

    internal sealed class ManagementUIService
    {
        private FakeColorTableBase _colorTable;

        internal object CurrentColorTable
        {
            get { return _colorTable; }
        }

        internal void ResetForTest()
        {
            _colorTable = null;
        }
    }
}

namespace IisDark.TestHost
{
    internal sealed class ColorResetForm : Form
    {
        internal object Service =
            new Microsoft.Web.Management.Host.UserInterface.ManagementUIService();
    }

    internal static class ColorResetTest
    {
        internal static ColorResetTestReport Run()
        {
            ColorResetTestReport result = new ColorResetTestReport();
            ColorResetForm form = null;
            try
            {
                result.Ready = HookRuntime.WaitUntilReady(5000);
                form = new ColorResetForm();
                Type visualColors = typeof(HookRuntime).Assembly.GetType(
                    "IisDark.Hook.IisVisualColors",
                    true);
                MethodInfo tryPatch = visualColors.GetMethod(
                    "TryPatchFrom",
                    BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo repatch = visualColors.GetMethod(
                    "RepatchCachedService",
                    BindingFlags.Static | BindingFlags.NonPublic);
                if (tryPatch == null || repatch == null)
                {
                    throw new InvalidOperationException("Metodos internos de IisVisualColors nao encontrados.");
                }

                tryPatch.Invoke(null, new object[] { form });
                result.AfterFirstPatch = CurrentColorTableType(form.Service);

                Reset(form);
                result.AfterReset = CurrentColorTableType(form.Service);

                repatch.Invoke(null, null);
                result.AfterSystemEventRepatch = CurrentColorTableType(form.Service);

                Reset(form);
                tryPatch.Invoke(null, new object[] { form });
                result.AfterTryPatchAgain = CurrentColorTableType(form.Service);
            }
            catch (Exception exception)
            {
                result.Error = exception.ToString();
            }
            finally
            {
                try
                {
                    if (form != null)
                    {
                        form.Dispose();
                    }
                }
                catch
                {
                }

                try
                {
                    result.Shutdown = HookRuntime.Shutdown(5000);
                }
                catch
                {
                }
            }

            return result;
        }

        private static void Reset(ColorResetForm form)
        {
            Microsoft.Web.Management.Host.UserInterface.ManagementUIService service =
                (Microsoft.Web.Management.Host.UserInterface.ManagementUIService)form.Service;
            service.ResetForTest();
        }

        private static string CurrentColorTableType(object service)
        {
            FieldInfo field = service.GetType().GetField(
                "_colorTable",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (field == null)
            {
                return "(field-missing)";
            }

            object value = field.GetValue(service);
            return value == null ? "(null)" : value.GetType().FullName;
        }
    }

    internal sealed class ColorResetTestReport
    {
        internal bool Ready;
        internal bool Shutdown;
        internal string AfterFirstPatch;
        internal string AfterReset;
        internal string AfterSystemEventRepatch;
        internal string AfterTryPatchAgain;
        internal string Error;

        internal string ToReportText()
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("colorResetTestReady=" + Ready);
            builder.AppendLine("colorResetTestShutdown=" + Shutdown);
            builder.AppendLine("colorResetTestAfterFirstPatch=" + AfterFirstPatch);
            builder.AppendLine("colorResetTestAfterReset=" + AfterReset);
            builder.AppendLine("colorResetTestAfterSystemEventRepatch=" + AfterSystemEventRepatch);
            builder.AppendLine("colorResetTestAfterTryPatchAgain=" + AfterTryPatchAgain);
            builder.AppendLine("colorResetTestError=" + (Error ?? string.Empty));
            return builder.ToString();
        }
    }
}
