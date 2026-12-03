// Native iOS haptics for LoveSurvival (UIKit feedback generators, iOS 10+).
// Called from HapticsBackends.cs via [DllImport("__Internal")].
#import <UIKit/UIKit.h>

extern "C" {

// style: 0 light, 1 medium, 2 heavy, 3 soft (iOS 13+), 4 rigid (iOS 13+)
void LS_HapticImpact(int style)
{
    if (@available(iOS 10.0, *)) {
        UIImpactFeedbackStyle s = UIImpactFeedbackStyleLight;
        if (style == 1) s = UIImpactFeedbackStyleMedium;
        else if (style == 2) s = UIImpactFeedbackStyleHeavy;
        else if (style == 3) { if (@available(iOS 13.0, *)) s = UIImpactFeedbackStyleSoft; }
        else if (style == 4) { if (@available(iOS 13.0, *)) s = UIImpactFeedbackStyleRigid; }
        UIImpactFeedbackGenerator *g = [[UIImpactFeedbackGenerator alloc] initWithStyle:s];
        [g prepare];
        [g impactOccurred];
    }
}

// type: 0 success, 1 warning, 2 error
void LS_HapticNotification(int type)
{
    if (@available(iOS 10.0, *)) {
        UINotificationFeedbackType t = UINotificationFeedbackTypeSuccess;
        if (type == 1) t = UINotificationFeedbackTypeWarning;
        else if (type == 2) t = UINotificationFeedbackTypeError;
        UINotificationFeedbackGenerator *g = [[UINotificationFeedbackGenerator alloc] init];
        [g prepare];
        [g notificationOccurred:t];
    }
}

void LS_HapticSelection()
{
    if (@available(iOS 10.0, *)) {
        UISelectionFeedbackGenerator *g = [[UISelectionFeedbackGenerator alloc] init];
        [g prepare];
        [g selectionChanged];
    }
}

}
