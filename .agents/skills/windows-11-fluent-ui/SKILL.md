---
name: windows-11-fluent-ui
description: Native Windows 11 Fluent Design System UI guidelines and WPF implementation patterns based on Microsoft Learn's Windows app design principles. Default UI skill for this project.
---

# Windows 11 Fluent UI Design Skill

Use this skill whenever designing, refactoring, or reviewing any UI in this project (main app, dialogs, or installer). Grounded in [Microsoft Learn: Design principles - Windows apps](https://learn.microsoft.com/en-us/windows/apps/design/design-principles).

## 1. Core Design Principles

1. **Effortless**
   - Keep workflows fast, focused, and friction-free.
   - Surface primary actions cleanly in the top action bar and keep destructive actions gated behind clear confirmations.
2. **Calm**
   - Use a soft, decluttered light surface hierarchy so the UI fades into the background and user data stands out.
   - Avoid harsh high-contrast dark-navy web-dashboard sidebars or saturated decorative chrome.
3. **Personal**
   - Respect user preferences, configurable rules, and safety modes without forcing raw config file editing.
4. **Familiar**
   - Follow native Windows 11 conventions: `NavigationView` left rail, top-left rounded content layer, standard titlebar with rounded corners, and predictable keyboard/mouse interactions.
5. **Complete + Coherent**
   - Apply the exact same Fluent 2 tokens, typography, and controls across every window (including `MainWindow` and `SetupWindow`).

## 2. Signature Elements & Concrete WPF Tokens

### Surface & Elevation Hierarchy (Light Theme)
- **Base Shell / Navigation Pane (`SidebarBg`):** `#F3F3F3`
- **Primary Content Layer (`PageBg`):** `#F9F9F9` with `CornerRadius="8,0,0,0"` and `1px` `#E5E5E5` top-left border
- **Elevated Cards (`CardBg`):** `#FFFFFF` with `BorderBrush="#E5E5E5"`, `BorderThickness="1"`, `CornerRadius="8"`, `Padding="16"`
- **Hover / Active Nav Item:** `#EAEAEA` (`CornerRadius="4"`) with a `3px` vertical `#0067C0` accent pill on the left

### Color & Semantic Status
- **Primary Accent (`AccentBlue`):** `#0067C0` (hover `#005A9E`)
- **Safe / Success:** `#0F7B0F` text on `#DFF6DD` fill
- **Caution / Review:** `#9D5D00` text on `#FFF4CE` fill
- **Danger / Protected:** `#C42B1C` text on `#FDE7E9` fill
- **Text Primary / Secondary:** `#1A1A1A` / `#5C5C5C`

### Typography & Iconography
- **Font Family:** `Segoe UI Variable Text, Segoe UI`
- **Icon Font:** `Segoe Fluent Icons, Segoe MDL2 Assets`
- **Type Scale:** Page title `22px SemiBold`, Section header `15–16px SemiBold`, Body `12.5–13px Regular`, Caption/Meta `11–12px`

### Native Window Chrome (DWM)
- Apply `Win11WindowChrome.ApplyLightTheme(window)` on `SourceInitialized` (`dwmapi.dll`):
  - `DWMWA_USE_IMMERSIVE_DARK_MODE` (`20`) = `0`
  - `DWMWA_WINDOW_CORNER_PREFERENCE` (`33`) = `2` (`DWMWCP_ROUND`)
  - `DWMWA_CAPTION_COLOR` (`35`) = `0x00F3F3F3`
  - `DWMWA_TEXT_COLOR` (`36`) = `0x001A1A1A`

### Motion & Controls
- **Buttons:** `CornerRadius="4"`, `Padding="12,6"` (secondary) / `"14,6"` (primary/danger).
- **TextBox:** `CornerRadius="4"`, `1px` `#D1D1D1` border, `#8A8A8A` bottom bar -> `2px` `#0067C0` focus bar.
- **ProgressBar:** `Height="5"`, `CornerRadius="3"`. For `IsIndeterminate="True"`, animate a marquee thumb (`TranslateTransform.X`) with `Storyboard RepeatBehavior="Forever"` so it never renders as a static line.
- **DataGrid:** `#F9F9F9` headers, `36px` rows, `#EFEFEF` horizontal gridlines, `#EBF3FC` row selection, virtualization enabled (`VirtualizingPanel.IsVirtualizing="True"`).
- **ToggleSwitch (`PillToggleStyle`):** `40x20` pill (`CornerRadius="10"`), `#0F7B0F` when ON, `#FFFFFF` with `#5C5C5C` border when OFF.

## 3. Project Checklist Before Shipping UI Changes
- [ ] New windows/dialogs call `Win11WindowChrome.ApplyLightTheme(this)` and use `Icon="pack://application:,,,/Resources/app.ico"`.
- [ ] All controls use `App.xaml` Fluent 2 styles and semantic colors (no ad-hoc `#0F172A` or `#2563EB` colors).
- [ ] Indeterminate progress bars have active marquee animation.
- [ ] Large lists/trees enable virtualization.
