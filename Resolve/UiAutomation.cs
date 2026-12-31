using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace LoupixDeck.Plugin.ColorDials.Resolve;

// The part of the Windows UI Automation COM API used by PrimariesReader. Methods that are only here to keep
// the vtable order are named Skip*.

internal static class Uia
{
    public const int NameProperty = 30005, AutomationIdProperty = 30011, ControlTypeProperty = 30003, IsOffscreenProperty = 30022, ToggleStateProperty = 30086;
    public const int TextType = 50020, CustomType = 50025, GroupType = 50026, CheckBoxType = 50002;
    public const int InvokePattern = 10000;
    public const int Children = 2, Descendants = 4;

    [SupportedOSPlatform("windows")]
    public static IUIAutomation Create() =>
        (IUIAutomation)Activator.CreateInstance(Type.GetTypeFromCLSID(new("ff48dba4-60ef-4201-aa87-54103eef594e"), true)!)!;
}

[ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IUIAutomation
{
    void SkipCompareElements();
    void SkipCompareRuntimeIds();
    IUIAutomationElement GetRootElement();
    IUIAutomationElement ElementFromHandle(nint window);
    void SkipElementFromPoint();
    void SkipGetFocusedElement();
    void SkipGetRootElementBuildCache();
    void SkipElementFromHandleBuildCache();
    void SkipElementFromPointBuildCache();
    void SkipGetFocusedElementBuildCache();
    void SkipCreateTreeWalker();
    void SkipControlViewWalker();
    void SkipContentViewWalker();
    void SkipRawViewWalker();
    void SkipRawViewCondition();
    void SkipControlViewCondition();
    void SkipContentViewCondition();
    IUIAutomationCacheRequest CreateCacheRequest();
    void SkipCreateTrueCondition();
    void SkipCreateFalseCondition();
    IUIAutomationCondition CreatePropertyCondition(int property, [MarshalAs(UnmanagedType.Struct)] object value);
}

[ComImport, Guid("352ffba8-0973-437c-a61f-f64cafd81df9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IUIAutomationCondition;

[ComImport, Guid("b32a92b5-bc25-4078-9c08-d7ee95c48e03"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IUIAutomationCacheRequest
{
    void AddProperty(int property);
}

[ComImport, Guid("14314595-b4bc-4055-95f2-58f2e42c9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IUIAutomationElementArray
{
    int GetLength();
    IUIAutomationElement GetElement(int index);
}

[ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IUIAutomationElement
{
    void SkipSetFocus();
    void SkipGetRuntimeId();
    void SkipFindFirst();
    void SkipFindAll();
    void SkipFindFirstBuildCache();
    IUIAutomationElementArray? FindAllBuildCache(int scope, IUIAutomationCondition condition, IUIAutomationCacheRequest cache);
    void SkipBuildUpdatedCache();
    [return: MarshalAs(UnmanagedType.Struct)]
    object? GetCurrentPropertyValue(int property);
    void SkipGetCurrentPropertyValueEx();
    [return: MarshalAs(UnmanagedType.Struct)]
    object? GetCachedPropertyValue(int property);
    void SkipGetCachedPropertyValueEx();
    void SkipGetCurrentPatternAs();
    void SkipGetCachedPatternAs();
    [return: MarshalAs(UnmanagedType.IUnknown)]
    object? GetCurrentPattern(int pattern);
}

[ComImport, Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IUIAutomationInvokePattern
{
    void Invoke();
}
