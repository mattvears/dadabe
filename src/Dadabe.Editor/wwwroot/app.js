(function () {
    var STORAGE_KEY = 'wa-color-scheme';

    function applyScheme(dark) {
        document.documentElement.classList.toggle('wa-dark', dark);
    }

    function getPreferredScheme() {
        var saved = localStorage.getItem(STORAGE_KEY);
        if (saved !== null) return saved === 'dark';
        return window.matchMedia('(prefers-color-scheme: dark)').matches;
    }

    // Apply immediately so there's no flash of the wrong scheme on load.
    applyScheme(getPreferredScheme());

    window.matchMedia('(prefers-color-scheme: dark)').addEventListener('change', function (event) {
        if (localStorage.getItem(STORAGE_KEY) === null) {
            applyScheme(event.matches);
        }
    });

    document.addEventListener('click', function (event) {
        var button = event.target.closest && event.target.closest('#color-scheme-button');
        if (!button) return;
        var toDark = !document.documentElement.classList.contains('wa-dark');
        applyScheme(toDark);
        localStorage.setItem(STORAGE_KEY, toDark ? 'dark' : 'light');
    });
})();

// Marks a clicked chord row/link as the active one. Result cards stack, so the
// highlight is cleared only within the card that owns the clicked element.
window.selectChordRow = function (el) {
    var scope = el.closest('.result-card') || document;
    scope.querySelectorAll('.pred-row--active, .chord-link--active').forEach(function (other) {
        other.classList.remove('pred-row--active', 'chord-link--active');
    });
    el.classList.add(el.classList.contains('chord-link') ? 'chord-link--active' : 'pred-row--active');
};

// Resolves which tuning a voicing lookup should use: while a song is active
// its tuning owns the shape (the global select mirrors it, see the song
// binding below), so that wins over any page-local tuning dropdown.
window.resolveVoicingTuning = function (fallbackSelectId) {
    var songSel = document.getElementById('global-song-select');
    if (songSel && songSel.value) {
        var globalTuningSel = document.getElementById('global-tuning-select');
        if (globalTuningSel && globalTuningSel.value) { return globalTuningSel.value; }
    }
    var fallback = fallbackSelectId && document.getElementById(fallbackSelectId);
    return (fallback && fallback.value) || 'DADABE';
};

// Serializes a VoicingOptionsFields panel (see that file's header comment)
// into a plain object, for callers that read the panel via hx-vals rather
// than hx-include. htmx's hx-include only reliably reflects live
// checked/value state when its target is (or is inside) a real <form> —
// that path goes through the browser's native FormData(form), which
// understands form-associated custom elements. A bare containing <div>
// (the Predictions and Song "Fill unpinned" panels are not wrapped in a
// <form> of their own) falls back to htmx's manual input/select/textarea
// walk, which doesn't recognize <wa-checkbox>/<wa-input> tag names at all —
// so toggling a checkbox there had no effect on the request actually sent.
window.collectVoicingOptions = function (containerId) {
    var el = document.getElementById(containerId);
    var out = {};
    if (!el) { return out; }
    el.querySelectorAll('wa-input, wa-select').forEach(function (field) {
        var name = field.getAttribute('name');
        if (name) { out[name] = field.value; }
    });
    el.querySelectorAll('wa-checkbox').forEach(function (field) {
        var name = field.getAttribute('name');
        if (name && field.checked) { out[name] = field.getAttribute('value') || 'true'; }
    });
    return out;
};

// "Require all tones" implies "require root" (a voicing sounding every tone
// necessarily sounds the root too) — force-check and disable requireRoot's
// checkbox whenever requireAllTones is checked. Scoped via closest('[id]')
// to the specific VoicingOptionsFields panel instance the checkbox lives in
// (Predictions/Voicings/Song each render their own copy — see that file's
// header comment — and each wrapper carries a unique id), since more than
// one copy can be present in the DOM at once.
window.onRequireAllTonesChange = function (allTonesCheckbox) {
    var panel = allTonesCheckbox.closest('[id]');
    var rootCheckbox = panel && panel.querySelector('wa-checkbox[name="requireRoot"]');
    if (!rootCheckbox) { return; }
    if (allTonesCheckbox.checked) {
        rootCheckbox.checked = true;
        rootCheckbox.disabled = true;
    } else {
        rootCheckbox.disabled = false;
    }
};

// Pins a voicing-result row to the active song section (v0.5.2 §9). Reads
// the row's static data via attributes (set server-side) and the dynamic
// active song/section straight from the header selects.
window.pinVoicing = function (btn) {
    var songSel = document.getElementById('global-song-select');
    var sectionSel = document.getElementById('global-section-select');
    var slug = songSel && songSel.value;
    var sectionId = sectionSel && sectionSel.value;
    var status = btn.closest('.result-card') && btn.closest('.result-card').querySelector('.pin-status');

    if (!slug || !sectionId) {
        if (status) { status.textContent = 'Select an active song and section (top right) before pinning.'; }
        return;
    }

    var body = new URLSearchParams();
    body.set('slug', slug);
    body.set('sectionId', sectionId);
    body.set('symbol', btn.getAttribute('data-symbol') || '');
    // No 'beats': the server defaults a new slot to one bar of the song's metre.
    body.set('comfortPct', btn.getAttribute('data-comfort') || '0');
    body.set('structure', btn.getAttribute('data-structure') || '');
    body.set('positions', btn.getAttribute('data-positions') || '[]');

    fetch('/api/songs/pin', { method: 'POST', body: body })
        .then(function (r) { return r.text(); })
        .then(function (html) { if (status) { status.innerHTML = html; } });
};

// Replaces a song section's pinned voicings with one voice-lead solution
// (v0.5.3 bug #6). The slug/section/steps are baked into the button's
// data attributes server-side, since the section that produced this
// result may no longer be the active one by the time the user clicks.
window.applyVoiceLead = function (btn) {
    var status = btn.closest('wa-card') && btn.closest('wa-card').querySelector('.apply-status');
    var body = new URLSearchParams();
    body.set('slug', btn.getAttribute('data-slug') || '');
    body.set('sectionId', btn.getAttribute('data-section') || '');
    body.set('steps', btn.getAttribute('data-steps') || '[]');

    fetch('/api/voiceleading/apply', { method: 'POST', body: body })
        .then(function (r) { return r.text(); })
        .then(function (html) { if (status) { status.innerHTML = html; } });
};

// Bridges the shell's global tuning select to a page's hidden form fields
// (#form-tuning / #form-tuning-name). Pages call window.bindTuningSelect()
// from their own inline script after render.
(function () {
    var STORAGE_KEY = 'dadabe-tuning';
    var sel, tuningField, nameField;

    function getLabel(val) {
        var opt = sel.querySelector('wa-option[value="' + val + '"]');
        return (opt && opt.getAttribute('data-name')) || val;
    }

    function write(val) {
        if (!val || val === 'undefined') return;
        if (tuningField) tuningField.value = val;
        if (nameField) nameField.value = getLabel(val);
        localStorage.setItem(STORAGE_KEY, val);
    }

    // wa-select emits the standard `change` event, not `wa-change`.
    function onChange() { write(sel.value); }

    // Options arrive via the select's own hx-get. Write the fields straight from
    // localStorage rather than round-tripping through sel.value, which may not be
    // ready if wa-select is still processing freshly-injected options.
    function restore() {
        var saved = localStorage.getItem(STORAGE_KEY);
        if (saved) { sel.value = saved; write(saved); }
        else { write(sel.value); }
    }

    function onAfterSwap() { setTimeout(restore, 0); }

    window.bindTuningSelect = function () {
        sel = document.getElementById('global-tuning-select');
        if (!sel) return;
        tuningField = document.getElementById('form-tuning');
        nameField = document.getElementById('form-tuning-name');
        sel.removeAttribute('disabled');

        // The select lives in the shell and outlives page swaps, so replace the
        // listeners each time instead of stacking one per navigation.
        sel.removeEventListener('change', onChange);
        sel.addEventListener('change', onChange);
        sel.removeEventListener('htmx:afterSwap', onAfterSwap);
        sel.addEventListener('htmx:afterSwap', onAfterSwap);

        restore();
    };

    // Exposed so the song binding (below) can force the tuning select to a
    // song's tuning without waiting on a real user interaction. Callable even
    // before bindTuningSelect() has ever run on this page (e.g. setting the
    // active song from the Songs page, which doesn't itself use the tuning
    // form fields) - global-tuning-select lives in the persistent header, so
    // it's always there to look up regardless of which page is showing.
    window.setActiveTuning = function (val) {
        if (!val) return;
        if (!sel) { sel = document.getElementById('global-tuning-select'); }
        if (!sel) return;
        sel.value = val;
        write(val);
    };
})();

// Active song / section (v0.5.2 §8, D37/D38). A song owns its tuning: while
// a song is active, the global tuning select is hidden entirely (nothing to
// choose — every pinned shape in the song is meaningless in another tuning)
// and replaced with a plain text display of the song's own tuning.
(function () {
    var SONG_KEY = 'dadabe-active-song';
    var SECTION_KEY = 'dadabe-active-section';
    var songSel, sectionSel, tuningSel, tuningDisplay, songLinkBtn;
    var activeSongTuning = null;

    function songField() { return document.getElementById('form-song'); }
    function sectionField() { return document.getElementById('form-section'); }

    function writeHiddenFields() {
        var sf = songField(), ef = sectionField();
        if (sf) { sf.value = (songSel && songSel.value) || ''; }
        if (ef) { ef.value = (sectionSel && sectionSel.value) || ''; }
    }

    function loadSections(slug, restoreId) {
        if (!sectionSel) { return; }
        if (!slug) {
            sectionSel.innerHTML = '';
            sectionSel.style.display = 'none';
            return;
        }
        fetch('/api/songs/' + encodeURIComponent(slug) + '/sections/options')
            .then(function (r) { return r.text(); })
            .then(function (html) {
                sectionSel.innerHTML = html;
                var hasSections = sectionSel.querySelectorAll('wa-option').length > 0;
                sectionSel.style.display = hasSections ? '' : 'none';
                if (hasSections) {
                    var toSelect = restoreId
                        && sectionSel.querySelector('wa-option[value="' + restoreId + '"]')
                        ? restoreId
                        : sectionSel.querySelector('wa-option').getAttribute('value');
                    sectionSel.value = toSelect;
                    localStorage.setItem(SECTION_KEY, toSelect || '');
                }
                writeHiddenFields();
                // sectionSel.value was just set above, right after freshly injecting
                // its <wa-option> children via innerHTML — wa-select needs a tick to
                // process newly-slotted options before .value reads back correctly
                // (see the identical restore()/onAfterSwap workaround for the tuning
                // select above), so defer rather than read it synchronously here.
                setTimeout(window.updatePinButtonsState, 0);
            })
            .catch(function () { /* section list is a convenience; ignore fetch failure */ });
    }

    // A voicing can only be pinned into an active song's active section (see
    // window.pinVoicing), so a pin button is meaningless without both selected.
    // Server-rendered pin buttons always look enabled; this is what actually
    // reflects the client-side active-song/section state onto them, since
    // that state has no server-side counterpart at render time.
    window.updatePinButtonsState = function () {
        var enabled = !!(songSel && songSel.value && sectionSel && sectionSel.value);
        document.querySelectorAll('.pin-btn').forEach(function (btn) {
            btn.disabled = !enabled;
            btn.title = enabled ? 'Pin to the active song section' : 'Select an active song and section (top right) before pinning';
        });
    };

    function onSongChange() {
        var slug = songSel.value;
        localStorage.setItem(SONG_KEY, slug || '');
        var opt = slug ? songSel.querySelector('wa-option[value="' + slug + '"]') : null;
        activeSongTuning = opt ? opt.getAttribute('data-tuning') : null;

        if (!slug) {
            if (tuningSel) { tuningSel.style.display = ''; }
            if (tuningDisplay) { tuningDisplay.style.display = 'none'; }
            if (songLinkBtn) { songLinkBtn.style.display = 'none'; }
            loadSections(null);
            writeHiddenFields();
            window.updatePinButtonsState();
            return;
        }

        if (activeSongTuning && window.setActiveTuning) {
            window.setActiveTuning(activeSongTuning);
        }
        if (tuningSel) { tuningSel.style.display = 'none'; }
        if (tuningDisplay) {
            tuningDisplay.textContent = activeSongTuning || '(tuning not set)';
            tuningDisplay.style.display = '';
        }
        if (songLinkBtn) { songLinkBtn.style.display = ''; }
        loadSections(slug, localStorage.getItem(SECTION_KEY));
        window.updatePinButtonsState();
    }

    function onSectionChange() {
        localStorage.setItem(SECTION_KEY, sectionSel.value || '');
        writeHiddenFields();
        window.updatePinButtonsState();
    }

    function restore() {
        // Called once synchronously (before the song options have even been
        // fetched) and again after they swap in. On that first call there's
        // nothing to restore yet — falling through to onSongChange() would
        // persist the select's still-empty value back to SONG_KEY, wiping out
        // the very song this function is trying to restore before the second,
        // correctly-timed call ever runs.
        if (songSel.querySelectorAll('wa-option').length === 0) { return; }

        var savedSong = localStorage.getItem(SONG_KEY);
        if (savedSong && songSel.querySelector('wa-option[value="' + savedSong + '"]')) {
            songSel.value = savedSong;
        }
        onSongChange();
    }

    // htmx:afterSwap fires the instant the freshly-fetched <wa-option>s are
    // injected via innerHTML — wa-select needs a tick after that to process
    // them before a `.value =` assignment actually sticks (same quirk as the
    // tuning select's onAfterSwap/restore above), so a same-tick restore()
    // silently no-ops and the active song never comes back after a reload.
    function onAfterSwap() { setTimeout(restore, 0); }

    window.bindSongSelect = function () {
        songSel = document.getElementById('global-song-select');
        sectionSel = document.getElementById('global-section-select');
        tuningSel = document.getElementById('global-tuning-select');
        tuningDisplay = document.getElementById('song-tuning-display');
        songLinkBtn = document.getElementById('song-link-button');
        if (!songSel) { return; }

        songSel.removeEventListener('change', onSongChange);
        songSel.addEventListener('change', onSongChange);
        songSel.removeEventListener('htmx:afterSwap', onAfterSwap);
        songSel.addEventListener('htmx:afterSwap', onAfterSwap);

        if (sectionSel) {
            sectionSel.removeEventListener('change', onSectionChange);
            sectionSel.addEventListener('change', onSectionChange);
        }

        restore();
    };

    // Quick-fill flow (song section -> Voicings): clicking an unpinned chord
    // in a song sets that song/section active, then navigates to /voicings
    // with the chord pre-filled so the user can pick and pin a voicing for
    // it immediately. Setting SECTION_KEY before onSongChange lets
    // loadSections' existing restoreId param land on the right section once
    // its (async) fetch resolves, rather than defaulting to the song's first.
    //
    // The header's song options load once per full page load, so a song
    // created since then has no <wa-option> there — and wa-select silently
    // drops a value with no matching option, leaving nothing active (so
    // pinning is disabled). Refetch the options first in that case.
    window.goToVoicingsForChord = function (slug, sectionId, chord) {
        localStorage.setItem(SECTION_KEY, sectionId || '');
        localStorage.setItem(SONG_KEY, slug || '');
        if (!songSel) { window.bindSongSelect(); }
        if (songSel && !songSel.querySelector('wa-option[value="' + slug + '"]')) {
            // restore() (via the select's htmx:afterSwap listener) re-applies
            // SONG_KEY/SECTION_KEY once the fresh options are processed.
            htmx.ajax('GET', '/api/songs/options', { target: songSel, swap: 'innerHTML' });
        } else {
            if (songSel) { songSel.value = slug; }
            onSongChange();
        }
        var url = '/voicings?chord=' + encodeURIComponent(chord);
        htmx.ajax('GET', url, {
            target: '#main-content',
            select: '#page-body',
            swap: 'innerHTML',
            push: url,
        });
    };

    // Navigates to the active song's detail page (the "Open song" header
    // button), the same SPA-style swap the nav buttons in PageShell use.
    window.goToActiveSong = function () {
        if (!songSel || !songSel.value) { return; }
        var url = '/songs/' + encodeURIComponent(songSel.value);
        htmx.ajax('GET', url, {
            target: '#main-content',
            select: '#page-body',
            swap: 'innerHTML',
            push: url,
        });
    };

    document.addEventListener('DOMContentLoaded', function () { window.bindSongSelect(); });

    // Voicing results (and other pin-button-bearing fragments) are swapped in
    // dynamically after the initial page load — re-apply the enabled/disabled
    // state to whatever pin buttons just arrived.
    document.addEventListener('htmx:afterSwap', function () {
        if (window.updatePinButtonsState) { window.updatePinButtonsState(); }
    });
})();
