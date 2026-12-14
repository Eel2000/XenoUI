# MAUI → XenoUI in 15 minutes

XenoUI replaces XAML + bindings with C# functions that return components. All snippets below use APIs that exist in this repo (see [`samples/SampleApp`](../samples/SampleApp)).

## Mental model

| MAUI | XenoUI |
|---|---|
| XAML page + code-behind | `XenoPage` with `Body()` returning a component tree |
| `INotifyPropertyChanged` + `Binding` | `State<T>` from `UseState(...)`; write `.Value` to update |
| `StackLayout` / `Grid` | `Column` / `Row` / `Box` / `ZStack` with `.Gap()`, `.Padding()`, `.CrossAxis()` |
| `Button.Clicked` | `Button("Text", () => ...)` |
| `Entry` | `TextField(state, "placeholder", InputOptions(...))` |
| `CollectionView` | `LazyColumn(items, rowBuilder, key: ...)` |
| `Shell` / `NavigationPage` | `Navigate<TPage>()`, `NavigationScaffold` for tabs/rail/drawer |
| Navigation parameters / query | `XenoPage<TArgs>` + `Navigate<TPage>(args)` |
| `DisplayAlert` / popups | `Alert`, `Dialog`, `Snackbar`, `Popup`, `BottomSheet` ([overlays](overlays.md)) |

## Counter

MAUI:
```xml
<VerticalStackLayout Padding="24" Spacing="16">
  <Label Text="{Binding CountText}" FontSize="28" />
  <Button Text="Increment" Command="{Binding IncrementCommand}" />
</VerticalStackLayout>
```
XenoUI:
```csharp
public sealed class HomePage : XenoPage
{
    private readonly State<int> _count = UseState(0);

    public override XenoComponent Body() =>
        Column(
            Text($"Count: {_count}", 28),
            Button("Increment", () => _count.Value++))
        .Gap(16).Padding(24);
}
```

## Lists

MAUI `CollectionView ItemsSource="{Binding People}"` + `DataTemplate` becomes:
```csharp
LazyColumn(People, name => PersonRow(name), key: name => name)
```
Only the visible window is materialized, so 10,000 items are fine.

## Forms

```csharp
TextField(_email, "name@example.com",
    InputOptions(NativeKeyboardType.Email, NativeInputAction.Next,
        autofill: NativeAutofillHint.Email, label: "Email address"),
    onAction: action => /* Next / Done */ { }).Height(54)
```
Password: `InputOptions(NativeKeyboardType.Password, secure: true, ...)` with `obscureText:`.

## Navigation

```csharp
// push, with a transition
Navigate<SettingsPage>(NavTransitions.SlideHorizontal());

// typed arguments
public sealed record ArticleDetailsArgs(Article Article);
public sealed class ArticleDetailsPage : XenoPage<ArticleDetailsArgs>
{
    public override void OnNavigatedTo(ArticleDetailsArgs args) => _model.Select(args.Article);
}
```
Bottom bar / rail / drawer / FAB: [NavigationScaffold](navigation-scaffold.md).

## What you give up (today)

- No platform widgets: controls are drawn, so they don't automatically follow OS look-and-feel.
- No full accessibility tree yet.
- No hot reload; use the `[Preview]` attribute in Visual Studio for instant component previews.
- Android is the validated target; iOS needs macOS validation.
