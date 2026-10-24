using Microsoft.Playwright;

namespace Dadabe.Editor.E2E.Tests;

/// <summary>
/// Interacting with Web Awesome's form-associated custom elements
/// (wa-input/wa-checkbox/wa-select/wa-details) needs plain JS property
/// access rather than Playwright's native Fill/Check/IsChecked/IsDisabled
/// helpers, which require a real &lt;input&gt;/&lt;select&gt; element (they
/// throw "Not a checkbox or radio button", or silently check the wrong
/// thing, against a custom element) — see the .value/.checked property-read
/// pattern already established in wwwroot/app.js (window.collectVoicingOptions
/// et al.) for why. Every method here is prefixed <c>Wa</c> specifically so
/// it can never silently lose to a same-named instance method on ILocator —
/// extension methods do that with no compiler warning. Tests here always
/// navigate via a real page load, not an SPA htmx swap, so — unlike the
/// upgrade-timing races documented in app.js and CHANGELOG.md — these reads
/// happen well after the custom elements have upgraded.
/// </summary>
public static class WaHelpers
{
    public static async Task WaSetValueAsync(this ILocator input, string value) =>
        await input.EvaluateAsync(
            "(el, v) => { el.value = v; el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); }",
            value);

    public static async Task<string> WaGetValueAsync(this ILocator input) =>
        await input.EvaluateAsync<string>("el => el.value");

    public static async Task<bool> WaIsCheckedAsync(this ILocator checkbox) =>
        await checkbox.EvaluateAsync<bool>("el => !!el.checked");

    public static async Task WaSetCheckedAsync(this ILocator checkbox, bool value) =>
        await checkbox.EvaluateAsync("(el, v) => { el.checked = v; }", value);

    public static async Task<bool> WaIsDisabledAsync(this ILocator element) =>
        await element.EvaluateAsync<bool>("el => !!el.disabled");

    /// <summary>Opens a (possibly collapsed) wa-details panel so its contents become interactable.</summary>
    public static async Task WaOpenAsync(this ILocator details) =>
        await details.EvaluateAsync("el => { el.open = true; }");
}
