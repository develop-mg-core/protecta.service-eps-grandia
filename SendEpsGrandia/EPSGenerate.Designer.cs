using System.ComponentModel;

namespace SendEpsGrandia;

partial class EPSGenerate
{
    private IContainer components = null;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            components?.Dispose();

        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        ServiceName = "SendEPSGrandia";
    }
}