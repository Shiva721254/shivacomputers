<?php

declare(strict_types=1);

return [
    'meta' => [
        'title' => 'Shiva Rescue OS: veilige pc-diagnose en herstel | Shiva Computers',
        'description' => 'Start uw Windows-pc niet meer op? Shiva Computers ontwikkelt Shiva Rescue OS: een eigen opstartbare werkomgeving voor veilige diagnose, gegevensherstel en reparatie.',
        'not_found_title' => 'Pagina niet gevonden | Shiva Rescue OS',
    ],

    'skip' => 'Direct naar de inhoud',
    'brand_sub' => 'Rescue OS',
    'nav' => [
        'label' => 'Onderdelen van Shiva Rescue OS',
        'why' => 'Waarom',
        'features' => 'Functies',
        'process' => 'Werkwijze',
        'safety' => 'Veiligheid',
        'status' => 'Status',
        'faq' => 'Vragen',
        'contact' => 'Contact',
    ],
    'lang_switch' => 'English',
    'lang_switch_label' => 'Read this page in English',

    'hero' => [
        'badge' => 'Technicus-tool · Release 1',
        'title' => 'Start uw pc niet meer op? Eerst uw gegevens veilig.',
        'lead' => 'Shiva Computers gebruikt Shiva Rescue OS: een eigen opstartbare werkomgeving voor diagnose, gegevensherstel en reparatie van Windows-pc\'s. Zo volgt elke reparatie hetzelfde veilige en vastgelegde proces, ook als Windows niet meer start.',
        'cta_primary' => 'Neem contact op',
        'cta_secondary' => 'Bekijk de werkwijze',
        'note' => 'Shiva Rescue OS is een interne werkomgeving voor de technici van Shiva Computers. Het is niet te koop en niet te downloaden.',
    ],

    'panel' => [
        'title' => 'Systeemscan',
        'device' => 'Laptop · Windows 11',
        'caption' => 'Voorbeeld met fictieve gegevens',
        'rows' => [
            ['label' => 'Processor', 'value' => 'Gedetecteerd', 'status' => 'ok', 'tag' => 'OK'],
            ['label' => 'Geheugen', 'value' => '16 GB, test aanbevolen', 'status' => 'info', 'tag' => 'INFO'],
            ['label' => 'Accu', 'value' => '42% van de oorspronkelijke capaciteit', 'status' => 'warn', 'tag' => 'LET OP'],
            ['label' => 'SSD', 'value' => 'Kritieke waarschuwing', 'status' => 'crit', 'tag' => 'KRITIEK'],
            ['label' => 'Windows-opstart', 'value' => 'Configuratiefout', 'status' => 'warn', 'tag' => 'HERSTEL'],
            ['label' => 'TPM en Secure Boot', 'value' => 'Aanwezig en actief', 'status' => 'ok', 'tag' => 'OK'],
        ],
        'advice_label' => 'Advies',
        'advice' => 'Eerst een kopie van de SSD maken, daarna pas repareren.',
    ],

    'why' => [
        'kicker' => 'Waarom',
        'title' => 'Een vaste werkwijze voor pc\'s die niet meer willen',
        'lead' => 'Bij een pc die niet opstart, telt elke handeling. Shiva Rescue OS brengt alle controles en hulpmiddelen samen in één omgeving met duidelijke veiligheidsregels.',
        'items' => [
            ['title' => 'Gegevens eerst', 'text' => 'Een falende schijf kan bij elke handeling verder beschadigen. Daarom maken we eerst een kopie van uw gegevens, voordat er iets wordt gerepareerd.'],
            ['title' => 'Altijd dezelfde controle', 'text' => 'Elke pc doorloopt dezelfde vaste reeks controles. De kwaliteit hangt dus niet af van toeval of van het hulpmiddel dat toevallig bij de hand is.'],
            ['title' => 'Een duidelijk rapport', 'text' => 'U ontvangt een helder rapport in het Nederlands of Engels: wat we hebben gevonden, wat u heeft goedgekeurd en wat we hebben gedaan.'],
        ],
    ],

    'features' => [
        'kicker' => 'Functies',
        'title' => 'Wat Shiva Rescue OS doet',
        'lead' => 'De eerste versie richt zich op diagnose zonder iets te wijzigen. Reparatiefuncties volgen pas als de veiligheidstests zijn doorstaan.',
        'first' => 'Eerste versie',
        'later' => 'Volgende versie',
        'items' => [
            ['title' => 'Hardwarecontrole', 'text' => 'Processor, geheugen, videokaart, moederbord, firmware, TPM, accu en sensoren in één overzicht.', 'phase' => 'first'],
            ['title' => 'Schijfgezondheid', 'text' => 'SMART- en NVMe-gegevens, partities en bestandssystemen. Ook BitLocker-versleuteling wordt herkend.', 'phase' => 'first'],
            ['title' => 'Rapportage', 'text' => 'Een rapport als PDF voor u, en een volledig dossier van elke reparatie voor ons.', 'phase' => 'first'],
            ['title' => 'Gegevensherstel', 'text' => 'Een kopie maken van een falende schijf, bestanden terughalen en gegevens overzetten naar een nieuwe schijf.', 'phase' => 'later'],
            ['title' => 'Windows-herstel', 'text' => 'Opstartproblemen en beschadigde systeembestanden herstellen met de officiële hulpmiddelen van Microsoft.', 'phase' => 'later'],
            ['title' => 'Installatie en veilig wissen', 'text' => 'Windows 11 installeren vanaf officiële media, en schijven aantoonbaar veilig wissen vóór hergebruik of verkoop.', 'phase' => 'later'],
        ],
    ],

    'process' => [
        'kicker' => 'Werkwijze',
        'title' => 'Zo verloopt een reparatie',
        'lead' => 'Elke opdracht doorloopt dezelfde zes stappen. Er wordt niets gerepareerd zonder uw akkoord.',
        'steps' => [
            ['title' => 'Intake', 'text' => 'We noteren het apparaat, de klachten en uw toestemming, en bespreken of er een back-up nodig is.'],
            ['title' => 'Diagnose', 'text' => 'We voeren controles uit die niets op uw pc veranderen.'],
            ['title' => 'Plan', 'text' => 'U krijgt de bevindingen, de mogelijke oplossingen en een kostenindicatie.'],
            ['title' => 'Akkoord', 'text' => 'U beslist. Ingrijpende stappen, zoals opnieuw installeren, keurt u apart goed.'],
            ['title' => 'Reparatie', 'text' => 'We voeren de afgesproken stappen uit, leggen alles vast en controleren het resultaat.'],
            ['title' => 'Oplevering', 'text' => 'U ontvangt het rapport. Tijdelijke kopieën van uw gegevens worden veilig verwijderd.'],
        ],
    ],

    'safety' => [
        'kicker' => 'Veiligheid',
        'title' => 'Uw gegevens, uw toestemming',
        'lead' => 'Een herstelomgeving heeft volledige toegang tot uw pc. Daarom zijn de veiligheidsregels in de software zelf ingebouwd, en niet alleen afspraken.',
        'items' => [
            ['title' => 'Alleen lezen, tenzij u akkoord geeft', 'text' => 'Uw schijf wordt standaard alleen gelezen. Een wijziging kan pas na een vastgelegde goedkeuring.'],
            ['title' => 'Eerst een kopie', 'text' => 'Bij een falende schijf beveiligen we eerst uw gegevens, voordat we iets anders doen.'],
            ['title' => 'Geen omwegen', 'text' => 'We omzeilen nooit wachtwoorden, BitLocker of andere beveiliging.'],
            ['title' => 'Geen sleutels bewaren', 'text' => 'Productsleutels, wachtwoorden en herstelsleutels komen nooit in logboeken of rapporten.'],
            ['title' => 'Versleutelde opslag', 'text' => 'Kopieën van uw gegevens staan op versleutelde schijven en worden na de oplevering verwijderd.'],
            ['title' => 'Volgens de AVG', 'text' => 'We verwerken alleen de gegevens die nodig zijn voor de reparatie, en niet langer dan nodig.'],
        ],
        'limits_title' => 'Eerlijk over de grenzen',
        'limits' => 'Software kan geen fysiek kapotte onderdelen repareren. Gegevensherstel kan daarom nooit worden gegarandeerd. Wel vergroten we de kans erop door altijd eerst een kopie te maken.',
    ],

    'pricing' => [
        'kicker' => 'Tarieven (incl. 21% btw)',
        'title' => 'Duidelijke prijzen voor herstel & reparatie',
        'lead' => 'Alle prijzen zijn inclusief 21% btw en worden altijd vooraf afgesproken. Geen verborgen kosten.',
        'items' => [
            ['title' => 'Diagnose aan balie / werkplaats', 'price' => '€30,00', 'text' => 'Alleen-lezen hardware- en schijfcontrole (€0 bij akkoord op reparatie).'],
            ['title' => 'Logisch gegevensherstel & back-up', 'price' => '€69,00', 'text' => 'Alleen-lezen bestandsback-up met SHA-256-verificatie bij niet-opstartende pc\'s (fysieke schade op offerte).'],
            ['title' => 'Windows 11 schone installatie', 'price' => '€35,00', 'text' => 'Schone Windows 11-installatie met stuurprogramma\'s en updates (zonder back-up).'],
            ['title' => 'Windows 11 herinstallatie + back-up', 'price' => '€99,00', 'text' => 'Eerst bestanden veiligstellen, schone installatie en gegevens terugzetten.'],
            ['title' => 'SSD-upgrade + gegevens overzetten', 'price' => '€79,00', 'text' => 'Arbeid en overzetten van gegevens (exclusief prijs van de SSD).'],
            ['title' => 'Hulp aan huis (Almere)', 'price' => '€65,00', 'text' => 'Eerste uur incl. €0 voorrijkosten binnen Almere (€15 per extra kwartier).'],
        ],
    ],

    'status' => [
        'kicker' => 'Status',
        'title' => 'Waar staan we?',
        'lead' => 'Shiva Rescue OS wordt in fasen gebouwd. Elke fase gaat pas in gebruik na uitgebreid testen op echte pc\'s.',
        'items' => [
            ['title' => 'Release 1: alleen-lezen diagnose', 'text' => 'Opstartbare alleen-lezen diagnoseomgeving met hardware- en schijfcontroles en rapportage.', 'when' => 'Actief · december 2026', 'state' => 'next'],
            ['title' => 'Release 2 (Fase 1): geverifieerde back-up', 'text' => 'Alleen-lezen klantback-up met toestemming en SHA-256-controle na kopiëren.', 'when' => 'Actief · december 2026', 'state' => 'next'],
            ['title' => 'Reparatie- en herstelfuncties', 'text' => 'Begeleid Windows-opstartherstel, installatie en aantoonbaar veilig wissen.', 'when' => 'Verwacht: 2027', 'state' => 'planned'],
            ['title' => 'Hulp op afstand', 'text' => 'Via Shiva Remote Support, ook als Windows niet meer start.', 'when' => 'Verwacht: 2028', 'state' => 'planned'],
        ],
        'states' => ['next' => 'Actief', 'planned' => 'Volgende fase'],
        'note' => 'De planning is indicatief en kan veranderen.',
    ],

    'faq' => [
        'kicker' => 'Vragen',
        'title' => 'Veelgestelde vragen',
        'items' => [
            ['q' => 'Kan ik Shiva Rescue OS kopen of downloaden?', 'a' => 'Nee. Shiva Rescue OS is een interne werkomgeving voor de technici van Shiva Computers. U profiteert ervan wanneer u uw pc door ons laat onderzoeken of repareren.'],
            ['q' => 'Kunnen jullie mijn pc nu al helpen?', 'a' => 'Ja. Computeronderhoud en -reparatie doen we nu al. Shiva Rescue OS maakt dat proces sneller, veiliger en beter vastgelegd. Neem contact op om uw situatie te bespreken.'],
            ['q' => 'Mijn schijf is versleuteld met BitLocker. Wat nu?', 'a' => 'Dan hebben we uw BitLocker-herstelsleutel nodig. Die staat vaak in uw Microsoft-account. We gebruiken de sleutel alleen tijdens de reparatie en slaan hem nooit op. Zonder sleutel zijn de versleutelde gegevens niet leesbaar; dat is precies het doel van BitLocker.'],
            ['q' => 'Kunnen jullie mijn gegevens altijd terughalen?', 'a' => 'Nee, dat kan niemand garanderen. Bij fysieke schade aan een schijf is herstel soms onmogelijk of alleen mogelijk via een gespecialiseerd laboratorium. We vertellen u na de diagnose eerlijk wat de kansen zijn.'],
            ['q' => 'Werkt het ook op een Mac?', 'a' => 'Nee. Shiva Rescue OS is gemaakt voor Windows-laptops en -desktops met een Intel- of AMD-processor. Apple-computers en pc\'s met een ARM-processor vallen erbuiten.'],
        ],
    ],

    'cta' => [
        'title' => 'Start uw pc niet meer op?',
        'text' => 'Neem contact op en beschrijf het probleem. We vertellen u eerlijk wat er mogelijk is, voordat er kosten worden gemaakt.',
        'button' => 'Neem contact op',
        'call' => 'Bel ons',
    ],

    'footer' => [
        'about' => 'Shiva Computers ontwikkelt software en websites, en verzorgt computeronderhoud en -reparatie. Ingeschreven bij de KVK.',
        'main_site' => 'Hoofdwebsite',
        'contact' => 'Contact',
        'privacy' => 'Privacyverklaring',
        'no_cookies' => 'Deze site gebruikt geen cookies en geen tracking.',
        'rights' => 'Shiva Computers',
    ],

    'not_found' => [
        'title' => 'Deze pagina bestaat niet',
        'text' => 'De pagina die u zoekt is verplaatst of heeft nooit bestaan.',
        'back' => 'Naar de startpagina',
    ],
];
