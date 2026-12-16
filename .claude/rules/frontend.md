---
paths:
  - "**/build.mjs"
  - "**/package.json"
  - "**/*.scss"
  - "**/*.cshtml"
  - "**/*.ts"
---

## Front-end (server-rendered Razor + plain JavaScript/TypeScript)

**Build (esbuild + sass)**
- Prefer **esbuild** (TypeScript bundling and minifying) and **sass** over a Gulp/browserify/Babel pipeline when there is no client framework and no dev server: far fewer packages and much faster builds. Expose it as `npm run build` (`tsc --noEmit` for types, since esbuild does not type-check, then `node build.mjs`).
- A build script names the pages (`src/<name>.ts`) and stylesheets (`scss/<name>.scss`); a new page is one more name in that list.
- Emit one self-contained script per page (IIFE format when views load plain `<script>` tags), minified, **with no source map in production** (an inline map ships the TypeScript source inside every `.min.js`); make a source map an opt-in environment variable for debugging.
- **Compress static assets once at build time** (Brotli 11 and gzip 9, as `x.min.js.pre.br` / `x.min.js.pre.gz`, skip files under 1 KB) and serve those copies from static-file middleware placed before `UseStaticFiles`, instead of compressing on every request. Ignore a copy older than its original. Give them their own names so they never collide with SDK-generated `.gz` files.
- A CI/publish script must run `npm run build` for any project with a `build.mjs`; a project it skips silently ships with missing `*.min.js`.
- **Import paths must match the file's case.** Windows hides mismatches that fail on a Linux build; esbuild warns (`different-path-case`) and `forceConsistentCasingInFileNames` should be on.
- Copy only the library files you use (e.g. specific Bootstrap and FontAwesome files) into `wwwroot/lib`, and keep generated output git-ignored.
- Cache-bust with `asp-append-version="true"` on `<script>` and `<link>` tags. Load a heavy script (such as a rich-text editor) only on the pages that need it.

**Legacy Gulp notes (only for a project that still has a gulpfile)**
- `gulp-sass` 6.x uses `style:`, not the legacy `outputStyle:`; the legacy name is silently ignored and gives uncompressed output.
- gulp 5's `gulp.src()` throws `ENOENT: scandir` if a task's destination directory does not exist (gulp 4 tolerated this): create git-ignored destination directories with `fs.mkdirSync(dir, { recursive: true })` right after declaring them.

**CSS and icons**
- **FontAwesome 5/6 icons need a style prefix (`fas`/`far`/`fab`); bare `fa fa-x` renders as a "tofu" box** when only `all.min.css` is linked (no `v4-shims.css`), because font-family/weight selection moved onto the style classes. Do not assume `fas` fits a brand or regular-only icon.
- No hard-coded colours in themeable SCSS: use CSS custom properties (`var(--bs-*)` or your own prefixed `--app-*`), so dark mode and themes work. Avoid Sass colour functions (`darken`, `mix`) on variables mapped to CSS custom properties.
- Read user-controlled state from a cookie only to switch known classes; validate it (allow-list or slug pattern, length cap).
