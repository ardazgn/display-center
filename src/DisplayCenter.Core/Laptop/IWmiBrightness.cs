namespace DisplayCenter.Core.Laptop;

/// <summary>The WMI calls behind built-in panel brightness.</summary>
internal interface IWmiBrightness
{
    /// <summary>Current brightness in percent, or null if the panel is not listed.</summary>
    int? Read(string devicePath);

    /// <summary>Returns false if the panel is not listed.</summary>
    bool Write(string devicePath, byte percent);
}
