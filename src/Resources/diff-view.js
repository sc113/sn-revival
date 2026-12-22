(() => {
    const theme = document.createElement('style');
    theme.textContent = `
        :root { color-scheme: light; }
        ::-webkit-scrollbar { width: 15px; height: 15px; background-color: var(--sweep-scroll-track); }
        ::-webkit-scrollbar-button:single-button:vertical {
            height: 15px; background: var(--sweep-scroll-track) center / 9px 5px no-repeat;
        }
        .sweep-scroll-hover::-webkit-scrollbar-button:single-button:vertical:decrement,
        ::-webkit-scrollbar-button:single-button:vertical:decrement:hover {
            background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='9' height='5'%3E%3Cpath fill='%23858d99' d='M0 5 4.5 0 9 5Z'/%3E%3C/svg%3E");
        }
        .sweep-scroll-hover::-webkit-scrollbar-button:single-button:vertical:increment,
        ::-webkit-scrollbar-button:single-button:vertical:increment:hover {
            background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='9' height='5'%3E%3Cpath fill='%23858d99' d='M0 0 4.5 5 9 0Z'/%3E%3C/svg%3E");
        }
        ::-webkit-scrollbar-thumb { background-color: var(--sweep-scroll-thumb); border-radius: 8px;
            border: 6px solid var(--sweep-scroll-track); }
        ::-webkit-scrollbar-thumb:hover { border-width: 5px; }
        ::-webkit-scrollbar-corner { background-color: var(--sweep-scroll-track); }
        body { --page-inset: 24px; margin: 0; padding: 2px var(--page-inset) 24px; color: #182333; background: #fff;
               font: 15px/1.55 "Segoe UI", system-ui, sans-serif; }
        .sweep-start { max-width: 38em; padding: 20px 0; }
        .sweep-start h1 { font-size: 1.4em; margin: 0 0 12px; }
        .sweep-start p { margin: 0 0 8px; }
        .sweep-summary-frame { position: relative; float: none; margin-bottom: 20px; }
        .sweep-summary { display: block; margin: 0; padding: 14px 18px; color: #243851;
            background: #eff5ff; border: 1px solid #cfdef1; border-left: 4px solid #245bae; border-radius: 6px; }
        .sweep-fold { display: flex; align-items: center; gap: 10px; list-style: none; padding: 3px 5px;
            cursor: pointer; color: #183b76; font-weight: 700; border-radius: 4px; }
        .sweep-fold::-webkit-details-marker { display: none; }
        .sweep-fold::before { content: ""; flex: 0 0 auto; width: .4em; height: .4em; margin: 0 .2em;
            border: solid #4871a4; border-width: 0 2px 2px 0; transform: rotate(-45deg); }
        details[open] > .sweep-fold::before { transform: translateY(-.1em) rotate(45deg); }
        .sweep-fold:hover { background: #e3edfc; }
        .sweep-fold:focus-visible { outline: 2px solid #245bae; outline-offset: 1px; }
        .sweep-summary-body { display: flow-root; overflow: clip; }
        .sweep-summary-body::before { content: ""; display: block; height: 7px; }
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
        .sweep-comments-grip { cursor: ns-resize; touch-action: none; user-select: none;
            width: 60px; height: 10px; position: absolute; bottom: 3px; left: calc(50vw - var(--page-inset)); transform: translateX(-50%); }
        .sweep-comments-grip::before { content: ""; display: block; position: relative; top: 4px;
            width: 30px; height: 2px; border-radius: 2px; margin: auto; background: currentColor; opacity: .28; }
        .sweep-comments-grip:hover::before, .sweep-comments-grip:active::before { opacity: .85; }
        .sweep-comment:has(.sweep-comment-time) { display: grid;
            grid-template-columns: max-content minmax(0, 1fr); align-items: baseline; gap: .75em; }
        .sweep-comment-time { color: #4c5c6f; font-size: .8em; font-variant-numeric: tabular-nums; white-space: nowrap; }
        .sweep-edit-tag { font-size: .78em; padding: 1px 5px; border-radius: 4px; background: #dfebfb; color: #244e88; }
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
        .sweep-bot-groups > summary { display: grid; place-items: center; float: left; margin-right: 4px;
            width: 1.6em; padding: 2px 0;
            list-style: none; border-radius: 5px; cursor: pointer; color: #245185; background: #e5effb;
            font-size: .9em; font-weight: 700; }
        .sweep-bot-groups > summary::-webkit-details-marker { display: none; }
        .sweep-bot-groups > summary::before { content: "+"; }
        .sweep-bot-groups[open] > summary::before { content: "−"; }
        .sweep-bot-groups > summary:hover { background: #cfdef1; }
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
            background: #f7c9d0;
            -webkit-box-decoration-break: clone; box-decoration-break: clone; }
        .sweep-diff .diff-addedline .diffchange, .sweep-diff .diff-addedline ins {
            color: #135134; background: #bde8cc; text-decoration: none;
            border-radius: 2px; }
        .sweep-diff .sweep-whitespace { white-space: break-spaces; }
        .diff-marker:has(.sweep-move)::before { content: none; }
        .diff-marker .sweep-move { display: inline-grid; place-items: center; width: 1.35em; height: 1.35em;
            color: #245bae; background: #e5efff; border-radius: 4px; font: 700 15px/1 "Segoe UI Symbol", sans-serif;
            text-decoration: none; border: none; cursor: pointer; padding: 0; }
        .diff-marker .sweep-move:hover, .diff-marker .sweep-move:focus-visible { outline: 2px solid #245bae; }
        .sweep-diff td.sweep-move-target { box-shadow: inset 0 0 0 2px #477ac5; border-radius: 4px; }
        .sweep-edit { display: none; font: inherit; cursor: pointer; }
        .sweep-editable .sweep-edit { display: inline-grid; place-items: center; float: right; margin-left: 8px;
            width: 2em; height: 1.65em; font: 1em/1 "Segoe UI Symbol", sans-serif;
            border-radius: 5px; padding: 0; color: #245bae; background: #fff;
            border: 1px solid #cfdae8; text-decoration: none; opacity: .45; }
        td:hover .sweep-edit, .sweep-edit:focus { opacity: 1; }
        .sweep-editable .sweep-line-editing > :is(.sweep-edit, .sweep-line-source, .sweep-line-draft),
        .sweep-line-staged > .sweep-line-source, .sweep-draft-actions[hidden], .sweep-line-draft[hidden] { display: none; }
        .sweep-line-staged > .sweep-edit { color: #17603e; background: #d5ebdf; border-color: #87b89e; opacity: 1; }
        .sweep-line-draft { white-space: pre-wrap; overflow-wrap: anywhere; }
        .sweep-line-editor { display: grid; grid-template-columns: minmax(0, 1fr) auto; align-items: start; gap: 5px; }
        .sweep-line-editor textarea { display: block; width: 100%; min-width: 0; box-sizing: border-box; min-height: 39px;
            padding: 5px 7px; color: #182333; background: #fff; border: 1px solid #245bae; border-radius: 5px;
            font: inherit; resize: vertical; }
        .sweep-line-actions { display: flex; gap: 4px; }
        .sweep-line-actions button { display: grid; place-items: center; width: 28px; height: 25px; padding: 0;
            border: 1px solid #cfdae8; border-radius: 5px; font: 17px/1 "Segoe UI Symbol", sans-serif; cursor: pointer; }
        .sweep-line-stage { background: #e3f4e9; color: #17603e; }
        .sweep-line-save { background: #e5efff; color: #245bae; }
        .sweep-draft-actions { display: flex; flex-wrap: wrap; gap: 6px 8px; align-items: center; justify-content: center;
            float: none; width: fit-content; max-width: 100%; box-sizing: border-box;
            margin: 0 auto 10px; padding: 7px 9px; background: #f2f6fb; border: 1px solid #cfdae8; border-radius: 5px;
            font-size: .92em; }
        .sweep-draft-actions button { background: #245bae; color: #fff; border: 1px solid #245bae; padding: 4px 9px;
            border-radius: 5px; font: inherit; cursor: pointer; }
        .sweep-draft-actions .sweep-draft-cancel { background: #fff; color: #245185; border-color: #cfdae8; }
        :is(.sweep-line-actions, .sweep-draft-actions) button:disabled { opacity: .5; cursor: default; }
        .sweep-draft-actions label { display: inline-flex; align-items: center; gap: 4px; }
        .sweep-line-status:empty { display: none; }
        .sweep-line-status { flex: 1 1 100%; text-align: center; }

        :root[data-sweep-theme="dark"] { color-scheme: dark; }
        [data-sweep-theme="dark"] body { color: #e6edf7; background: #1b2432; }
        [data-sweep-theme="dark"] .sweep-summary { color: #d0dced; background: #23334a; border-color: #425974;
            border-left-color: #82b4fa; }
        [data-sweep-theme="dark"] :is(.sweep-fold, .sweep-page-heading h1) { color: #dce9ff; }
        [data-sweep-theme="dark"] :is(.sweep-fold:hover, .sweep-bot-groups > summary:hover) { background: #304865; }
        [data-sweep-theme="dark"] .sweep-fold::before { border-color: #a4c9ff; }
        [data-sweep-theme="dark"] :is(.sweep-summary-mode, .sweep-author-empty, .sweep-authors-note) { color: #b3c0d2; }
        [data-sweep-theme="dark"] .sweep-comments { border-top-color: #425974; }
        [data-sweep-theme="dark"] .sweep-comment-time { color: #b3c0d2; }
        [data-sweep-theme="dark"] .sweep-size { color: #bad5f8; background: #2b3d56; }
        [data-sweep-theme="dark"] :is(.sweep-size.added, .sweep-user-clear) { color: #9be3bd; background: #253e36; }
        [data-sweep-theme="dark"] :is(.sweep-size.removed, .sweep-user-blocked) { color: #ffb2c0; background: #462c3a; }
        [data-sweep-theme="dark"] .sweep-authors-grid { background: #1b2432; border-color: #425974; }
        [data-sweep-theme="dark"] .sweep-authors table { color: #d0dced; }
        [data-sweep-theme="dark"] .sweep-authors thead th { background: #2d405b; color: #dce9ff; }
        [data-sweep-theme="dark"] .sweep-authors tbody :is(th, td) { border-color: #344459; }
        [data-sweep-theme="dark"] .sweep-authors tbody tr:nth-child(even) { background: #222f41; }
        [data-sweep-theme="dark"] .sweep-user-group,
        [data-sweep-theme="dark"] .sweep-bot-groups > summary { color: #bad5f8; background: #2b4160; }
        [data-sweep-theme="dark"] .sweep-group-bot { color: #c0ccdc; background: #384353; }
        [data-sweep-theme="dark"] .sweep-group-temp { color: #ffbbc3; background: #4d313c; }
        [data-sweep-theme="dark"] .sweep-group-review { color: #e2caff; background: #443555; }
        [data-sweep-theme="dark"] .sweep-group-admin { color: #f9d594; background: #4c4030; box-shadow: none; }
        .sweep-author-guest { background: #d8f5ff; }
        .sweep-author-account { background: #d8fff1; }
        [data-sweep-theme="dark"] .sweep-author-guest { background: #294863; }
        [data-sweep-theme="dark"] .sweep-author-account { background: #284737; }
        [data-sweep-theme="dark"] a { color: #a4c9ff !important; }
        [data-sweep-theme="dark"] a[data-sweep-exists="true"] { color: #9be3bd !important; }
        [data-sweep-theme="dark"] a[data-sweep-exists="false"] { color: #ffadb8 !important; }
        [data-sweep-theme="dark"] .diff-lineno { color: #d0dced; background: #29394f; }
        [data-sweep-theme="dark"] .sweep-diff td { color: #e6edf7; }
        [data-sweep-theme="dark"] .sweep-diff .diff-context { background: #202b3b; }
        [data-sweep-theme="dark"] .sweep-diff .diff-deletedline { background: #402a36; }
        [data-sweep-theme="dark"] .sweep-diff .diff-addedline { background: #263f35; }
        [data-sweep-theme="dark"] .sweep-diff .diff-deletedline :is(.diffchange, del) {
            color: #ffe4e9; background: #793d50; }
        [data-sweep-theme="dark"] .sweep-diff .diff-addedline :is(.diffchange, ins) {
            color: #e9fbef; background: #407354; }
        [data-sweep-theme="dark"] .sweep-diff .diff-addedline .sweep-whitespace {
            background: #92d5a7; }
        [data-sweep-theme="dark"] .sweep-edit-tag { background: #2b4160; color: #bad5f8; }
        :root { --wiki-removed: #ffdc84; --wiki-added: #9acff8; }
        [data-sweep-theme="dark"] { --wiki-removed: #75571e; --wiki-added: #365c91; }
        [data-sweep-diff]:not([data-sweep-diff="color"]) .sweep-diff td:is(.diff-addedline,.diff-deletedline) {
            background: transparent; border: 1px solid color-mix(in srgb, var(--wiki-change) 72%, transparent);
            border-inline-start-width: 4px; border-radius: 4px;
            font-family: Consolas, monospace; }
        [data-sweep-diff]:not([data-sweep-diff="color"]) .sweep-diff .diff-addedline { --wiki-change: var(--wiki-added); }
        [data-sweep-diff]:not([data-sweep-diff="color"]) .sweep-diff .diff-deletedline { --wiki-change: var(--wiki-removed); }
        [data-sweep-diff]:not([data-sweep-diff="color"]) .sweep-diff .diff-context { font-family: Consolas, monospace; }
        [data-sweep-diff]:not([data-sweep-diff="color"]) .sweep-diff td :is(.diffchange, ins, del) {
            color: inherit; background: var(--wiki-change); font-weight: 700; box-shadow: none; text-decoration: none; }
        .sweep-inline-diff { display: none; width: 100%; table-layout: fixed; border-collapse: collapse; }
        [data-sweep-diff="inline"] .sweep-inline-diff { display: table; }
        .sweep-inline-diff td { padding: 0; font: 14px/1.7 Consolas, monospace; color: inherit; }
        .sweep-inline-diff td div { white-space: pre-wrap; overflow-wrap: anywhere; tab-size: 4; }
        .sweep-inline-diff .mw-diff-inline-header {
            margin: 16px 0 6px; font: 600 14px/1.45 "Segoe UI", sans-serif; white-space: normal; }
        .sweep-inline-diff td :is(ins, del) {
            color: inherit; text-decoration: none; -webkit-box-decoration-break: clone; box-decoration-break: clone; }
        .sweep-inline-diff td ins { background: var(--wiki-added); }
        .sweep-inline-diff td del { background: var(--wiki-removed); }
        [data-sweep-diff="inline"] .sweep-diff:has(.diff-addedline, .diff-deletedline),
        [data-sweep-diff="inline"] .sweep-diff:has(.diff-addedline, .diff-deletedline) > tbody { display: block; }
        [data-sweep-diff="inline"] .sweep-diff:has(.diff-addedline, .diff-deletedline) > colgroup,
        [data-sweep-diff="inline"] .sweep-diff :is(.diff-empty, .diff-lineno + .diff-lineno, .diff-context ~ .diff-context),
        [data-sweep-diff="inline"] .sweep-diff .diff-context ~ .diff-marker:has(+ .diff-context) { display: none; }
        [data-sweep-diff="inline"] .sweep-diff:has(.diff-addedline, .diff-deletedline) tr {
            display: grid; grid-template-columns: 2.05em minmax(0, 1fr); align-items: stretch; row-gap: 2px; margin-bottom: 2px; }
        [data-sweep-diff="inline"] .sweep-diff .diff-lineno { grid-column: 1 / -1; }
        [data-sweep-diff="inline"] .sweep-inline-diff ~ .sweep-diff { display: none; }
        [data-sweep-theme="dark"] .sweep-diff td.sweep-move-target { box-shadow: inset 0 0 0 2px #92bcff; }
        [data-sweep-theme="dark"] :is(.sweep-edit, .sweep-move, .sweep-line-save) {
            color: #a4c9ff; background: #2d4565; border-color: #4c6687; }
        [data-sweep-theme="dark"] :is(.sweep-line-stage, .sweep-line-staged > .sweep-edit) {
            color: #b2eacb; background: #2e4b3e; border-color: #527965; }
        [data-sweep-theme="dark"] :is(.sweep-draft-actions, .sweep-draft-actions .sweep-draft-cancel, .sweep-line-editor textarea) {
            color: #e6edf7; background: #202e42; border-color: #4c6687; }
        [data-sweep-theme="dark"] .sweep-preview :is(.wikitable, .infobox, .navbox, .thumbinner, pre) {
            color: #e6edf7; background-color: #23334a; border-color: #425974; }
        [data-sweep-theme="dark"] .sweep-preview :where(#toc, .toc, .ambox, .tmbox, .ombox, .fmbox, .imbox, .cmbox, .messagebox) {
            color: #e6edf7 !important; background-color: #23334a !important;
            border-block-color: #425974 !important; border-right-color: #425974 !important; }
        [data-sweep-theme="dark"] .sweep-preview :is(.ambox-delete, .ambox-speedy, .ambox-serious, .fmbox-warning) {
            background-color: #382630 !important; border-left-color: #e48493 !important; }
        [data-sweep-theme="dark"] .sweep-preview :is(h1, h2, h3, h4, h5, h6) {
            color: #e6edf7 !important; border-color: #425974; }
        [data-sweep-theme="dark"] .sweep-preview .tocnumber { color: #b3c0d2; }
        [data-sweep-theme="dark"] .sweep-preview .toctext { color: inherit; }
        [data-sweep-theme="dark"] .sweep-preview :is(.ambox, .messagebox) :is(.mbox-text, .ambox-text, small) {
            color: inherit; }
        [data-sweep-theme="dark"] .sweep-preview hr { border-color: #425974; color: #425974; background: #425974; }
        .sweep-preview .infobox th[scope="row"] { min-width: 6.5em; overflow-wrap: normal; word-break: normal; }
        [data-sweep-theme="dark"] .sweep-preview :is(.wikitable, .infobox) th:not([style]) {
            color: #e6edf7; background-color: #2d405b; border-color: #425974; }
        [data-sweep-theme="dark"] .sweep-preview :is(.wikitable, .infobox) td:not([style]) {
            color: #e6edf7; background-color: #23334a; border-color: #425974; }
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
    let scrollHover;
    function setScrollHover(element) {
        if (element === scrollHover) return;
        scrollHover?.classList.remove('sweep-scroll-hover');
        scrollHover = element;
        scrollHover?.classList.add('sweep-scroll-hover');
    }
    document.addEventListener('pointermove', event => {
        const list = event.target.closest('.sweep-comments ul');
        if (list && event.clientX >= list.getBoundingClientRect().right - 22)
            setScrollHover(list);
        else
            setScrollHover(event.clientX >= innerWidth - 22 ? document.documentElement : null);
    }, { passive: true });
    document.addEventListener('pointerleave', () => setScrollHover(null));
    const post = message => window.chrome.webview.postMessage(message);
    document.addEventListener('pointerdown', () => post({ type: 'pointer' }), true);
    const summary = document.querySelector('.sweep-summary');
    if (summary) {
        const frame = document.createElement('div');
        frame.className = 'sweep-summary-frame';
        summary.before(frame);
        const grip = document.createElement('div');
        grip.className = 'sweep-comments-grip';
        frame.append(summary, grip);

        const heading = summary.querySelector('summary');
        const body = document.createElement('div');
        body.className = 'sweep-summary-body';
        while (heading.nextSibling) body.append(heading.nextSibling);
        summary.append(body);
        const comments = body.querySelector('.sweep-comments > ul');
        let drag;
        const reset = () => {
            body.style.removeProperty('max-height');
            comments?.style.removeProperty('max-height');
        };
        heading.addEventListener('click', reset);
        comments?.parentElement.addEventListener('toggle', reset);
        grip.onpointerdown = event => {
            if (event.button !== 0) return;
            grip.setPointerCapture(event.pointerId);
            drag = { y: event.clientY, height: summary.open ? body.getBoundingClientRect().height : 0 };
        };
        grip.onpointermove = event => {
            if (!drag) return;
            const height = Math.max(0, drag.height + event.clientY - drag.y);
            if (summary.open !== (height > 0)) summary.open = height > 0;
            if (!summary.open) return;

            // Shrink the comment list first, then clip the rest up to the title.
            if (comments?.parentElement.open) {
                const fixed = body.scrollHeight - comments.clientHeight;
                comments.style.maxHeight = Math.max(0, Math.min(comments.scrollHeight, height - fixed)) + 'px';
            }
            body.style.maxHeight = height + 'px';
        };
        grip.onlostpointercapture = () => { drag = null; };
        grip.ondblclick = () => {
            drag = null;
            summary.open = true;
            reset();
        };
    }
    const authors = () => document.getElementById('authors');
    let editOptions = null;
    const edits = new Map();
    let actions = null;
    let saving = false;
    let reportedDraft = false;
    let moveHighlightTimer;

    window.sweepNetInline = content => {
        const diff = document.querySelector('.sweep-diff');
        if (!diff || document.querySelector('.sweep-inline-diff')) return;
        const table = document.createElement('table');
        table.className = 'sweep-inline-diff';
        table.innerHTML = content;
        diff.before(table);
    };

    window.sweepNetScroll = keepAuthors => {
        if (keepAuthors && (authors()?.innerHTML || document.querySelector('.sweep-comments'))) return;
        const inline = document.documentElement.dataset.sweepDiff === 'inline';
        const changed = (inline && document.querySelector('.sweep-inline-diff :is(ins, del)')) ||
            document.getElementById('first_difference');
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
        if (link) {
            link.dataset.sweepExists = exists;
            link.style.color = exists ? '#167044' : '#a82435';
        }
    };

    window.sweepNetEdit = options => {
        editOptions = options;
        document.documentElement.classList.add('sweep-editable');
    };

    const lineText = line => line.editor?.value ?? line.staged ?? line.original;
    const changedLines = () => [...edits.values()].filter(line => lineText(line) !== line.original);

    const updateControls = () => {
        const dirty = changedLines().length > 0;
        actions.panel.hidden = !dirty && !saving && !actions.status.textContent;
        actions.save.disabled = actions.cancel.disabled = saving || !dirty;
        actions.minor.disabled = saving;
        for (const line of edits.values()) {
            if (!line.editor) continue;
            line.editor.readOnly = saving;
            line.stage.disabled = saving;
            line.save.disabled = saving || lineText(line) === line.original;
        }
        if (reportedDraft !== dirty) {
            reportedDraft = dirty;
            post({ type: 'draft', dirty });
        }
    };

    window.sweepNetStatus = ({ message, busy, saved }) => {
        if (!actions) return;
        saving = busy;
        for (const id of saved ?? []) {
            const line = edits.get(id);
            if (!line) continue;
            line.original = lineText(line);
            line.source.textContent = line.original;
            line.staged = null;
            closeLineEditor(line);
        }
        actions.status.textContent = message;
        updateControls();
    };

    window.sweepNetFocusDraft = () => {
        if (!actions || actions.panel.hidden) return;
        actions.panel.scrollIntoView({ block: 'center' });
        actions.save.focus({ preventScroll: true });
    };

    const editButton = (text, label, className, click) => {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = className;
        button.textContent = text;
        button.title = label;
        button.setAttribute('aria-label', label);
        button.addEventListener('click', click);
        return button;
    };

    const applyLines = lines => {
        if (saving || lines.length === 0) return;
        const pieces = lines.map(line => ({ id: line.id, text: lineText(line) }));
        saving = true;
        actions.status.textContent = '';
        updateControls();
        post({ type: 'apply', pieces, minor: actions.minor.checked });
    };

    const createDraftActions = () => {
        const panel = document.createElement('div');
        panel.className = 'sweep-draft-actions';
        panel.hidden = true;
        const minor = document.createElement('input');
        minor.type = 'checkbox';
        const note = document.createElement('label');
        note.append(minor, editOptions.minor);
        const save = editButton(editOptions.apply, editOptions.apply, 'sweep-draft-save', () => applyLines(changedLines()));
        const cancel = editButton(editOptions.discard, editOptions.discard, 'sweep-draft-cancel', () => {
            const pencil = changedLines()[0]?.pencil;
            for (const line of edits.values()) {
                line.staged = null;
                closeLineEditor(line);
            }
            actions.status.textContent = '';
            updateControls();
            pencil?.focus({ preventScroll: true });
        });
        const status = document.createElement('span');
        status.className = 'sweep-line-status';
        status.setAttribute('role', 'status');
        panel.append(save, cancel, note, status);
        document.querySelector('.sweep-inline-diff, .sweep-diff').before(panel);
        return { panel, save, cancel, minor, status };
    };

    const closeLineEditor = line => {
        line.editor?.parentElement.remove();
        line.editor = null;
        line.cell.classList.remove('sweep-line-editing');
        line.cell.classList.toggle('sweep-line-staged', line.staged !== null);
        line.draft.hidden = line.staged === null;
        line.draft.textContent = line.staged ?? '';
    };

    const openLineEditor = pencil => {
        if (saving) return;
        const id = Number(pencil.dataset.sweepEdit);
        let line = edits.get(id);
        if (!line) {
            const cell = pencil.closest('td');
            const source = cell.querySelector('.sweep-line-source');
            const draft = document.createElement('div');
            draft.className = 'sweep-line-draft';
            draft.hidden = true;
            cell.append(draft);
            line = { id, cell, source, draft, pencil, original: source.textContent, staged: null };
            edits.set(id, line);
        }
        actions ??= createDraftActions();
        const blockHeight = (line.staged === null ? line.source : line.draft).getBoundingClientRect().height;
        const section = document.createElement('div');
        section.className = 'sweep-line-editor';
        const editor = document.createElement('textarea');
        line.editor = editor;
        editor.dataset.sweepPiece = id;
        editor.value = line.staged ?? line.original;
        editor.style.height = Math.ceil(blockHeight + 8) + 'px';
        editor.setAttribute('aria-label', pencil.title);
        editor.addEventListener('input', () => {
            actions.status.textContent = '';
            updateControls();
        });
        editor.addEventListener('keydown', event => {
            if (event.key !== 'Escape' || saving) return;
            event.preventDefault();
            closeLineEditor(line);
            updateControls();
            pencil.focus({ preventScroll: true });
        });
        const lineActions = document.createElement('div');
        lineActions.className = 'sweep-line-actions';
        line.stage = editButton('✓', editOptions.stage, 'sweep-line-stage', () => {
            line.staged = editor.value === line.original ? null : editor.value;
            closeLineEditor(line);
            updateControls();
            pencil.focus({ preventScroll: true });
        });
        line.save = editButton('💾', editOptions.saveLine, 'sweep-line-save', () => applyLines([line]));
        lineActions.append(line.stage, line.save);
        line.cell.classList.add('sweep-line-editing');
        section.append(editor, lineActions);
        line.cell.append(section);
        updateControls();
        editor.focus({ preventScroll: true });
        lineActions.scrollIntoView({ block: 'nearest' });
    };

    const preview = document.querySelector('main.sweep-preview');
    function followPreviewLink(link, open) {
        const url = new URL(link.href);
        if (!['https:', 'http:'].includes(url.protocol)) return;
        if (!open && url.origin === new URL(document.baseURI).origin) {
            let title;
            if (url.pathname.startsWith('/wiki/')) {
                try { title = decodeURIComponent(url.pathname.slice(6)); } catch { return; }
            } else if (url.pathname.endsWith('/index.php') && !url.searchParams.has('diff') && !url.searchParams.has('oldid')) {
                title = url.searchParams.get('title');
            }
            if (title) {
                link.id ||= 'preview-' + crypto.randomUUID();
                post({ type: 'link', id: link.id, title: title.replaceAll('_', ' '), open: false });
                return;
            }
        }
        post({ type: 'external', url: url.href });
    }

    if (preview) {
        const bar = document.createElement('div');
        bar.style.cssText = 'position:fixed;right:18px;top:8px;z-index:2147483647;background:Canvas;color:CanvasText;padding:6px;border:1px solid GrayText;border-radius:6px;box-shadow:0 2px 8px #0003';
        bar.hidden = true;
        const input = document.createElement('input');
        input.type = 'search';
        input.placeholder = 'Ctrl+F';
        const close = () => { bar.hidden = true; input.blur(); };
        function find(backwards) {
            const found = !input.value || window.find(input.value, false, backwards, true);
            input.style.outline = found ? '' : '2px solid #e05260';
            input.focus({ preventScroll: true });
        }
        bar.append(input);
        for (const [icon, shortcut, action] of [['↑', 'Shift+Enter', () => find(true)], ['↓', 'Enter', () => find(false)], ['×', 'Esc', close]]) {
            const button = document.createElement('button');
            button.textContent = icon;
            button.title = shortcut;
            button.onclick = action;
            bar.append(button);
        }
        bar.onkeydown = event => {
            if (event.key === 'Escape' || event.key === 'Enter') {
                event.preventDefault();
                event.stopPropagation();
                if (event.key === 'Escape') close(); else find(event.shiftKey);
            }
        };
        document.body.append(bar);
        window.sweepFind = () => { bar.hidden = false; input.focus(); input.select(); };
    }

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
            if (hash && !hash.startsWith('#') && preview?.contains(link)) {
                followPreviewLink(link, event.ctrlKey || event.metaKey);
            } else if (hash?.startsWith('#') && hash.length > 1) {
                let name = hash.slice(1);
                try { name = decodeURIComponent(name); } catch {}
                const destination = document.getElementById(name) || document.getElementsByName(name)[0];
                if (destination) {
                    const target = link.dataset.sweepMove ? destination.closest('td') || destination : destination;
                    target.scrollIntoView({ block: 'center', inline: 'nearest' });
                    if (link.dataset.sweepMove) {
                        window.clearTimeout(moveHighlightTimer);
                        document.querySelector('.sweep-move-target')?.classList.remove('sweep-move-target');
                        target.classList.add('sweep-move-target');
                        moveHighlightTimer = window.setTimeout(() => target.classList.remove('sweep-move-target'), 2200);
                    }
                }
            }
        }
    });

    const editing = target => Boolean(target.closest('textarea, input, [contenteditable], .sweep-line-actions, .sweep-draft-actions'));
    document.addEventListener('focusin', event => post({ type: 'focus', editing: editing(event.target) }));
    document.addEventListener('focusout', () => post({ type: 'focus', editing: false }));
    document.addEventListener('keydown', event => {
        if (preview && event.ctrlKey && event.code === 'KeyF') {
            event.preventDefault();
            window.sweepFind();
            return;
        }
        if (editing(event.target) || event.target.closest('summary, button[data-sweep-edit], button[data-sweep-move]')) return;
        const key = event.keyCode | (event.shiftKey ? 0x10000 : 0) |
            (event.ctrlKey ? 0x20000 : 0) | (event.altKey ? 0x40000 : 0);
        if (event.code === 'Space') event.preventDefault();
        post({ type: 'shortcut', key });
    });
})();
