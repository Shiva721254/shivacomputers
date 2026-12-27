<?php

declare(strict_types=1);

/*
 * The Shiva Computers main menu, shared by shivacomputers.nl, rescue.shivacomputers.nl and assist.shivacomputers.nl.
 *
 * Product-site compatibility menu for the repair-only main website. Keep both product-site copies aligned.
 * Preserve direct product home links and the stable /services alias; coordinate release with the main-site candidate.
 *
 * Each link names the site it lives on ('main', 'rescue', 'assist') and its path after /{language}.
 * The site addresses come from each site's own configuration, so local Docker ports work too.
 */

return [
    'labels' => [
        'navigation' => ['en' => 'Main menu', 'nl' => 'Hoofdmenu'],
        'menu' => ['en' => 'Menu', 'nl' => 'Menu'],
        'home' => ['en' => 'Shiva Computers home page', 'nl' => 'Startpagina Shiva Computers'],
        'languages' => ['en' => 'Language', 'nl' => 'Taal'],
    ],
    'items' => [
        [
            'key' => 'home',
            'site' => 'main',
            'path' => '',
            'label' => ['en' => 'Home', 'nl' => 'Home'],
        ],
        [
            'key' => 'computer-support',
            'label' => ['en' => 'Computer Support', 'nl' => 'Computerondersteuning'],
            'children' => [
                [
                    'key' => 'services',
                    'site' => 'main',
                    'path' => '/services',
                    'label' => ['en' => 'Overview', 'nl' => 'Overzicht'],
                    'description' => ['en' => 'Computer repair and support', 'nl' => 'Computerreparatie en ondersteuning'],
                ],
                [
                    'key' => 'assist',
                    'site' => 'assist',
                    'path' => '',
                    'label' => ['en' => 'Shiva Assist', 'nl' => 'Shiva Assist'],
                    'description' => ['en' => 'Windows diagnostics, in development', 'nl' => 'Windows-diagnose, in ontwikkeling'],
                ],
                [
                    'key' => 'rescue',
                    'site' => 'rescue',
                    'path' => '',
                    'label' => ['en' => 'Shiva Rescue OS', 'nl' => 'Shiva Rescue OS'],
                    'description' => ['en' => 'Part of Shiva Recovery, in development', 'nl' => 'Onderdeel van Shiva Recovery, in ontwikkeling'],
                ],
                [
                    'key' => 'remote',
                    'site' => 'main',
                    'path' => '/remote-support',
                    'label' => ['en' => 'Shiva Remote', 'nl' => 'Shiva Remote'],
                    'description' => ['en' => 'Remote help by enquiry', 'nl' => 'Hulp op afstand op aanvraag'],
                ],
                [
                    'key' => 'repair-services',
                    'site' => 'main',
                    'path' => '/computer-support/repair-services',
                    'label' => ['en' => 'Repair services', 'nl' => 'Reparatiediensten'],
                    'description' => ['en' => 'Diagnosis, maintenance and next steps', 'nl' => 'Diagnose, onderhoud en vervolgstappen'],
                ],
            ],
        ],
        [
            'key' => 'about',
            'site' => 'main',
            'path' => '/about',
            'label' => ['en' => 'About', 'nl' => 'Over ons'],
        ],
        [
            'key' => 'contact',
            'site' => 'main',
            'path' => '/contact',
            'label' => ['en' => 'Contact', 'nl' => 'Contact'],
        ],
    ],
];
