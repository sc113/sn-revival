(() => {
    const theme = document.createElement('style');
    theme.textContent = `
        body { margin: 0; padding: 2px 24px 24px; color: #182333; background: #fff;
               font: 15px/1.55 "Segoe UI", system-ui, sans-serif; }
        .sweep-summary { display: block; margin: 0 0 20px; padding: 14px 18px; color: #243851;
            background: #eff5ff; border: 1px solid #cfdef1; border-left: 4px solid #245bae; border-radius: 6px; }
        .sweep-fold { display: flex; align-items: center; gap: 10px; list-style: none; padding: 3px 5px;
            cursor: pointer; color: #183b76; font-weight: 700; border-radius: 4px; }
        .sweep-fold::-webkit-details-marker { display: none; }
        .sweep-fold::before { content: ""; flex: 0 0 auto; width: .4em; height: .4em; margin: 0 .2em;
            border: solid #4871a4; border-width: 0 2px 2px 0; transform: rotate(-45deg); }
        details[open] > .sweep-fold::before { transform: translateY(-.1em) rotate(45deg); }
        .sweep-fold:hover { background: #e3edfc; }
        .sweep-fold:focus-visible { outline: 2px solid #245bae; outline-offset: 1px; }
        .sweep-summary[open] > .sweep-page-heading { margin-bottom: 7px; }
        .sweep-page-heading h1 { display: flex; align-items: center; flex-wrap: wrap; justify-content: space-between;
            gap: 5px 12px; flex: 1; min-width: 0; margin: 0; color: #183b76;
            font-size: 1.3em; font-weight: 700; line-height: 1.25; overflow-wrap: anywhere; }
        .sweep-page-heading h1 > span:first-child { min-width: 0; }
        .sweep-size { border-radius: 6px; padding: 3px 9px; background: #e1ebf9; color: #245185;
            white-space: nowrap; font-size: .7em; font-weight: 700; font-variant-numeric: tabular-nums; }
        .sweep-size.added { background: #def2e8; color: #17603e; }
        .sweep-size.removed { background: #f7e3e8; color: #8f2d43; }
        .sweep-summary a.sweep-user-link { color: #174d91; text-decoration: underline; text-underline-offset: .14em; }
        .sweep-summary-mode { color: #4c5c6f; font-weight: 600; }
        .sweep-summary div { float: none; }
        .sweep-versions { display: flex; flex-wrap: wrap; gap: 6px 26px; margin-top: 7px; font-size: .92em; }
        .sweep-comments { margin-top: 12px; padding-top: 5px; border-top: 1px solid #cfdef1; }
        .sweep-comments ul { list-style: none; padding: 0; margin: 3px 0 0; max-height: 9em;
            overflow: auto; overflow-wrap: anywhere; }
        .sweep-comment + .sweep-comment { margin-top: 4px; }
        #authors:empty { display: none; }
        .sweep-authors { margin-top: 12px; }
        .sweep-authors-grid { margin-top: 5px; overflow-x: auto; background: #fff; border: 1px solid #cfdef1; border-radius: 7px; }
        .sweep-authors table { width: 100%; table-layout: auto; border-collapse: collapse;
            color: #243851; font-size: .88em; padding: 0; }
        .sweep-authors :is(th, td) { padding: 8px 10px; height: auto; text-align: left; vertical-align: middle; }
        .sweep-authors thead th { background: #e4eefb; color: #183b76; font-weight: 700; }
        .sweep-authors tbody :is(th, td) { border-top: 1px solid #e3eaf4; }
        .sweep-authors tbody th { font-weight: 650; }
        .sweep-authors tbody tr:nth-child(even) { background: #f6f9fe; }
        .sweep-author-count, .sweep-author-date { font-variant-numeric: tabular-nums; }
        .sweep-authors :is(.sweep-author-name, .sweep-author-count, .sweep-author-date, .sweep-author-block) {
            width: 1%; white-space: nowrap; }
        .sweep-authors :is(.sweep-author-count, .sweep-author-date) { text-align: right; }
        .sweep-authors .sweep-author-block { text-align: center; }
        .sweep-user-groups { display: flex; flex-wrap: wrap; align-items: flex-start; gap: 4px; }
        .sweep-user-group, .sweep-user-blocked, .sweep-user-clear { border-radius: 5px; padding: 2px 6px;
            font-weight: 600; white-space: nowrap; }
        .sweep-user-group { color: #234f8d; background: #e5effb; font-size: .9em; }
        .sweep-group-bot { color: #48576a; background: #edf0f4; }
        .sweep-group-temp { color: #913d4a; background: #f9e9ec; }
        .sweep-group-review { color: #633b92; background: #efe6fa; }
        .sweep-group-admin { color: #734a13; background: #f9edd9; box-shadow: inset 0 0 0 1px #e8d6b4; }
        .sweep-bot-groups { flex: 1 0 1.7em; min-width: 0; }
        .sweep-bot-groups > summary { display: inline-grid; place-items: center; width: 1.6em; padding: 2px 0;
            list-style: none; border-radius: 5px; cursor: pointer; color: #245185; background: #e5effb;
            font-size: .9em; font-weight: 700; }
        .sweep-bot-groups > summary::-webkit-details-marker { display: none; }
        .sweep-bot-groups > summary::before { content: "+"; }
        .sweep-bot-groups[open] > summary::before { content: "−"; }
        .sweep-bot-groups > summary:hover { background: #cfdef1; }
        .sweep-bot-groups > div { margin-top: 4px; }
        .sweep-user-blocked { color: #8a263a; background: #fcebed; }
        .sweep-user-clear { color: #1d6544; background: #e7f5ed; }
        .sweep-author-empty, .sweep-authors-note { color: #4c5c6f; }
        .sweep-diff { width: 100%; table-layout: fixed; border-collapse: separate; border-spacing: 0 2px; }
        .sweep-marker { width: 2.05em; }
        .sweep-preview { display: block; overflow-wrap: anywhere; }
        .diff-lineno { color: #4c5c6f; font-weight: 600; background: #f2f6fb; padding: 8px 10px; }
        .diff-addedline, .diff-deletedline, .diff-context { padding: 5px 10px; overflow-wrap: anywhere; }
        td > div { float: none; }
        .sweep-diff td div { float: none; max-width: 100%; }
        .sweep-diff td :is(a, div, span.diffchange, ins, del) { overflow-wrap: anywhere; }
        .diff-marker::before { content: attr(data-marker); }
        .sweep-diff .diff-deletedline { background: #fcebed; }
        .sweep-diff .diff-addedline { background: #e7f5ed; }
        .sweep-diff .diff-deletedline .diffchange, .sweep-diff .diff-deletedline del {
            color: #7e2335; text-decoration: none; border-radius: 2px;
            background: linear-gradient(to bottom, #f7c9d0 54%, #aa3149 54%, #aa3149 calc(54% + 1.5px), #f7c9d0 calc(54% + 1.5px));
            -webkit-box-decoration-break: clone; box-decoration-break: clone; }
        .sweep-diff .diff-addedline .diffchange, .sweep-diff .diff-addedline ins {
            color: #135134; background: #bde8cc; text-decoration: none;
            border-radius: 2px; box-shadow: inset 0 -1px #2f8056; }
        .sweep-diff .sweep-whitespace { white-space: break-spaces; }
        .diff-marker:has(.sweep-move)::before { content: none; }
        .diff-marker .sweep-move { display: inline-grid; place-items: center; width: 1.35em; height: 1.35em;
            color: #245bae; background: #e5efff; border-radius: 4px; font: 700 15px/1 "Segoe UI Symbol", sans-serif;
            text-decoration: none; border: none; cursor: pointer; padding: 0; }
        .diff-marker .sweep-move:hover, .diff-marker .sweep-move:focus-visible { outline: 2px solid #245bae; }
        .sweep-move-target > td { box-shadow: inset 0 0 0 2px #477ac5; }
        .sweep-edit { display: none; font: inherit; cursor: pointer; }
        .sweep-editable .sweep-edit { display: inline-grid; place-items: center; float: right; margin-left: 8px;
            width: 2em; height: 1.65em; font: 1em/1 "Segoe UI Symbol", sans-serif;
            border-radius: 5px; padding: 0; color: #245bae; background: #fff;
            border: 1px solid #cfdae8; text-decoration: none; opacity: .45; }
        td:hover .sweep-edit, .sweep-edit:focus { opacity: 1; }
        .sweep-editable .sweep-line-editing > :is(.sweep-edit, .sweep-line-source) { display: none; }
        .sweep-line-editor textarea { display: block; width: 100%; box-sizing: border-box; min-height: 72px;
            padding: 7px; color: #182333; background: #fff; border: 1px solid #245bae; border-radius: 5px;
            font: inherit; resize: vertical; }
        .sweep-line-actions { display: flex; flex-wrap: wrap; gap: 6px 8px; align-items: center; margin-top: 6px;
            font-size: .92em; }
        .sweep-line-actions button { background: #245bae; color: #fff; border: 1px solid #245bae; padding: 4px 9px;
            border-radius: 5px; font: inherit; cursor: pointer; }
        .sweep-line-actions .sweep-line-cancel { background: #fff; color: #245185; border-color: #cfdae8; }
        .sweep-line-actions button:disabled { opacity: .5; cursor: default; }
        .sweep-line-actions label { display: inline-flex; align-items: center; gap: 4px; }
        .sweep-line-status:not(:empty) { flex: 1 1 100%; }
    `;
    document.head.append(theme);
    document.querySelectorAll('.sweep-diff .diffchange').forEach(change => {
        if (/^[\s\u00a0]+$/.test(change.textContent)) change.classList.add('sweep-whitespace');
    });
    document.querySelectorAll('.diff-marker a[href^="#"]').forEach(link => {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'sweep-move';
        button.dataset.sweepMove = link.getAttribute('href');
        button.title = link.title;
        button.setAttribute('aria-label', link.title);
        button.textContent = link.classList.contains('mw-diff-movedpara-left') ? '↪' : '↩';
        link.replaceWith(button);
    });
    const post = message => window.chrome.webview.postMessage(message);
    const authors = () => document.getElementById('authors');
    let editOptions = null;
    let activeEditor = null;
    let actions = null;
    let saving = false;

    window.sweepNetScroll = keepAuthors => {
        if (keepAuthors && (authors()?.innerHTML || document.querySelector('.sweep-comments'))) return;
        const changed = document.getElementById('first_difference');
        if (changed && (!keepAuthors || changed.getBoundingClientRect().top > window.innerHeight * .75)) {
            changed.scrollIntoView();
            window.scrollBy(0, -35);
        }
    };

    window.sweepNetAuthors = (content, scrollTop) => {
        const container = authors();
        if (container) {
            const wasOpen = container.querySelector('details')?.open;
            container.innerHTML = content;
            const details = container.querySelector('details');
            if (details && wasOpen !== undefined) details.open = wasOpen;
        }
        if (scrollTop) window.scrollTo(0, 0);
    };

    window.sweepNetLink = (id, exists) => {
        const link = document.getElementById(id);
        if (link) link.style.color = exists ? '#167044' : '#a82435';
    };

    window.sweepNetEdit = options => {
        editOptions = options;
        document.documentElement.classList.add('sweep-editable');
    };

    const openEditors = () => [...document.querySelectorAll('.sweep-line-editor textarea')];
    const changedEditors = () => openEditors().filter(editor => editor.value !== editor.defaultValue);
    const updateSaveButton = () => { actions.save.disabled = saving || changedEditors().length === 0; };
    const activateEditor = editor => {
        if (activeEditor !== editor) {
            activeEditor = editor;
            editor.parentElement.append(actions.panel);
        }
        updateSaveButton();
    };

    const setEditStatus = ({ message, busy, saved }) => {
        if (!actions) return;
        saving = busy;
        for (const editor of openEditors()) {
            editor.readOnly = busy;
            if (saved) editor.defaultValue = editor.value;
        }
        actions.minor.disabled = actions.cancel.disabled = busy;
        actions.status.textContent = message;
        updateSaveButton();
    };
    window.sweepNetStatus = setEditStatus;

    const createActions = () => {
        const panel = document.createElement('div');
        panel.className = 'sweep-line-actions';
        const minor = document.createElement('input');
        minor.type = 'checkbox';
        const note = document.createElement('label');
        note.append(minor, editOptions.minor);
        const save = document.createElement('button');
        save.type = 'button';
        save.textContent = editOptions.apply;
        save.addEventListener('click', () => {
            const pieces = changedEditors()
                .map(editor => ({ id: Number(editor.dataset.sweepPiece), text: editor.value }));
            if (pieces.length && !saving) {
                setEditStatus({ message: '', busy: true });
                post({ type: 'apply', pieces, minor: minor.checked });
            }
        });
        const cancel = document.createElement('button');
        cancel.type = 'button';
        cancel.className = 'sweep-line-cancel';
        cancel.textContent = editOptions.cancel;
        cancel.addEventListener('click', () => {
            const section = activeEditor.parentElement;
            const cell = section.parentElement;
            section.remove();
            cell.classList.remove('sweep-line-editing');
            actions.status.textContent = '';
            activeEditor = null;
            const remaining = openEditors().at(-1);
            if (remaining) activateEditor(remaining);
            cell.querySelector('[data-sweep-edit]').focus({ preventScroll: true });
        });
        const status = document.createElement('span');
        status.className = 'sweep-line-status';
        status.setAttribute('role', 'status');
        panel.append(save, cancel, note, status);
        return { panel, save, cancel, minor, status };
    };

    const openLineEditor = pencil => {
        if (saving) return;
        const cell = pencil.closest('td');
        const section = document.createElement('section');
        section.className = 'sweep-line-editor';
        const editor = document.createElement('textarea');
        editor.dataset.sweepPiece = pencil.dataset.sweepEdit;
        editor.defaultValue = cell.querySelector('.sweep-line-source').textContent;
        editor.setAttribute('aria-label', pencil.title);
        actions ??= createActions();
        editor.addEventListener('input', updateSaveButton);
        editor.addEventListener('focus', () => activateEditor(editor));
        cell.classList.add('sweep-line-editing');
        section.append(editor);
        cell.append(section);
        activateEditor(editor);
        editor.focus({ preventScroll: true });
        section.scrollIntoView({ block: 'nearest' });
    };

    document.addEventListener('click', event => {
        const link = event.target.closest('a, button[data-sweep-edit], button[data-sweep-move]');
        if (!link) return;
        event.preventDefault();
        if (link.dataset.sweepUser) {
            post({ type: 'user', name: link.textContent.trim() });
        } else if (link.dataset.sweepLink && link.id) {
            post({ type: 'link', id: link.id, title: link.textContent.trim(), open: event.ctrlKey || event.metaKey });
        } else if (link.dataset.sweepEdit && editOptions) {
            if (!link.closest('.sweep-line-editing')) openLineEditor(link);
        } else {
            const hash = link.dataset.sweepMove || link.getAttribute('href');
            if (hash?.startsWith('#') && hash.length > 1) {
                let name = hash.slice(1);
                try { name = decodeURIComponent(name); } catch {}
                const destination = document.getElementById(name) || document.getElementsByName(name)[0];
                if (destination) {
                    const row = destination.closest('tr') || destination;
                    row.scrollIntoView({ block: 'center' });
                    const previous = document.querySelector('.sweep-move-target');
                    previous?.classList.remove('sweep-move-target');
                    row.classList.add('sweep-move-target');
                    window.setTimeout(() => row.classList.remove('sweep-move-target'), 1800);
                }
            }
        }
    });

    const editing = target => Boolean(target.closest('textarea, input, [contenteditable], .sweep-line-actions'));
    document.addEventListener('focusin', event => post({ type: 'focus', editing: editing(event.target) }));
    document.addEventListener('focusout', () => post({ type: 'focus', editing: false }));
    document.addEventListener('keydown', event => {
        if (editing(event.target) || event.target.closest('summary, button[data-sweep-edit], button[data-sweep-move]')) return;
        const key = event.keyCode | (event.shiftKey ? 0x10000 : 0) |
            (event.ctrlKey ? 0x20000 : 0) | (event.altKey ? 0x40000 : 0);
        if (event.code === 'Space') event.preventDefault();
        post({ type: 'shortcut', key });
    });
})();
