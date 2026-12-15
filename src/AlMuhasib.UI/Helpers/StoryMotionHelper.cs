using System.Windows;

namespace AlMuhasib.UI.Helpers;

/// <summary>قرار تشغيل الحركات في قصة النشاط — يحترم «تقليل الحركة» وإعدادات ويندوز.</summary>
public static class StoryMotionHelper
{
    public static bool ShouldAnimate(bool reduceMotion) =>
        !reduceMotion && SystemParameters.ClientAreaAnimation;
}
