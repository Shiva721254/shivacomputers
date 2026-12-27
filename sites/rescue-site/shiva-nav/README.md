# shiva-nav: product-site compatibility menu (1.1.0)

The Assist and Rescue product sites use the same bilingual repair-oriented menu. The main standalone website's repair-only candidate uses local product introduction pages; the product sites intentionally link directly to the product home pages and preserve the current-product indicator.

- Home, overview (`/services` legacy alias), repair services, remote enquiries, About and Contact point to the main site in the visitor's language.
- Assist and Rescue OS retain their independent origins; no software-development or portfolio link remains.
- No SannaSoft destination is guessed. Do not deploy independently before checking all target routes against the actual hosting release.
- The shared kit consists of `menu.php`, `Navigation.php`, `header.php` and the navigation CSS/logo assets. Keep both product copies aligned, preserve safe origin validation, and run each site's tests.
- Version 1.1.0 is a compatibility candidate, not identical to main-site 2.1.0. The CSS cache key is updated with the accessibility focus style.
- Product navigation, API, downloads, release manifests and local language-switch paths are unchanged.
