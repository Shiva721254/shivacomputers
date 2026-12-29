<?php

declare(strict_types=1);

return [
    'meta' => [
        'title' => 'Shiva Rescue OS: safe PC diagnosis and repair | Shiva Computers',
        'description' => 'Windows PC won\'t start? Shiva Computers is building Shiva Rescue OS: its own bootable environment for safe diagnosis, data recovery and repair.',
        'not_found_title' => 'Page not found | Shiva Rescue OS',
    ],

    'skip' => 'Skip to content',
    'brand_sub' => 'Rescue OS',
    'nav' => [
        'label' => 'Shiva Rescue OS sections',
        'why' => 'Why',
        'features' => 'Features',
        'process' => 'Process',
        'safety' => 'Safety',
        'status' => 'Status',
        'faq' => 'FAQ',
        'contact' => 'Contact',
    ],
    'lang_switch' => 'Nederlands',
    'lang_switch_label' => 'Lees deze pagina in het Nederlands',

    'hero' => [
        'badge' => 'Technician tool · Release 1',
        'title' => 'PC won\'t start? Your data comes first.',
        'lead' => 'Shiva Computers uses Shiva Rescue OS: its own bootable environment for diagnosing, recovering and repairing Windows PCs. Every repair follows the same safe, documented process, even when Windows no longer starts.',
        'cta_primary' => 'Get in touch',
        'cta_secondary' => 'See how it works',
        'note' => 'Shiva Rescue OS is an in-house environment for Shiva Computers technicians. It is not for sale and cannot be downloaded.',
    ],

    'panel' => [
        'title' => 'System scan',
        'device' => 'Laptop · Windows 11',
        'caption' => 'Example with fictional data',
        'rows' => [
            ['label' => 'Processor', 'value' => 'Detected', 'status' => 'ok', 'tag' => 'OK'],
            ['label' => 'Memory', 'value' => '16 GB, test recommended', 'status' => 'info', 'tag' => 'INFO'],
            ['label' => 'Battery', 'value' => '42% of original capacity', 'status' => 'warn', 'tag' => 'WORN'],
            ['label' => 'SSD', 'value' => 'Critical warning', 'status' => 'crit', 'tag' => 'CRITICAL'],
            ['label' => 'Windows startup', 'value' => 'Configuration error', 'status' => 'warn', 'tag' => 'REPAIR'],
            ['label' => 'TPM and Secure Boot', 'value' => 'Present and active', 'status' => 'ok', 'tag' => 'OK'],
        ],
        'advice_label' => 'Advice',
        'advice' => 'Copy the SSD first, then repair.',
    ],

    'why' => [
        'kicker' => 'Why',
        'title' => 'A fixed process for PCs that won\'t cooperate',
        'lead' => 'When a PC won\'t start, every action counts. Shiva Rescue OS brings all checks and tools together in one environment with clear safety rules.',
        'items' => [
            ['title' => 'Data first', 'text' => 'A failing drive can degrade further with every action. That is why we copy your data first, before anything is repaired.'],
            ['title' => 'The same checks every time', 'text' => 'Every PC goes through the same fixed set of checks, so quality never depends on chance or on whichever tool happens to be at hand.'],
            ['title' => 'A clear report', 'text' => 'You receive a clear report in Dutch or English: what we found, what you approved and what we did.'],
        ],
    ],

    'features' => [
        'kicker' => 'Features',
        'title' => 'What Shiva Rescue OS does',
        'lead' => 'The first version focuses on diagnosis without changing anything. Repair features follow only after their safety tests have passed.',
        'first' => 'First version',
        'later' => 'Next version',
        'items' => [
            ['title' => 'Hardware check', 'text' => 'Processor, memory, graphics, motherboard, firmware, TPM, battery and sensors in one overview.', 'phase' => 'first'],
            ['title' => 'Drive health', 'text' => 'SMART and NVMe data, partitions and file systems. BitLocker encryption is detected too.', 'phase' => 'first'],
            ['title' => 'Reporting', 'text' => 'A PDF report for you, and a complete record of every repair for us.', 'phase' => 'first'],
            ['title' => 'Data recovery', 'text' => 'Copy a failing drive, recover files and move your data to a new drive.', 'phase' => 'later'],
            ['title' => 'Windows repair', 'text' => 'Fix startup problems and damaged system files with Microsoft\'s official tools.', 'phase' => 'later'],
            ['title' => 'Installation and secure erasure', 'text' => 'Install Windows 11 from official media, and erase drives verifiably before reuse or resale.', 'phase' => 'later'],
        ],
    ],

    'process' => [
        'kicker' => 'Process',
        'title' => 'How a repair works',
        'lead' => 'Every job follows the same six steps. Nothing is repaired without your approval.',
        'steps' => [
            ['title' => 'Intake', 'text' => 'We record the device, the symptoms and your consent, and discuss whether a backup is needed.'],
            ['title' => 'Diagnosis', 'text' => 'We run checks that change nothing on your PC.'],
            ['title' => 'Plan', 'text' => 'You receive the findings, the possible solutions and a cost estimate.'],
            ['title' => 'Approval', 'text' => 'You decide. Major steps, such as reinstalling Windows, are approved separately.'],
            ['title' => 'Repair', 'text' => 'We carry out the agreed steps, record everything and verify the result.'],
            ['title' => 'Delivery', 'text' => 'You receive the report. Temporary copies of your data are securely deleted.'],
        ],
    ],

    'safety' => [
        'kicker' => 'Safety',
        'title' => 'Your data, your consent',
        'lead' => 'A rescue environment has full access to your PC. That is why the safety rules are built into the software itself, not just written down.',
        'items' => [
            ['title' => 'Read-only unless you approve', 'text' => 'Your drive is read-only by default. Any change requires a recorded approval.'],
            ['title' => 'Copy first', 'text' => 'If a drive is failing, we secure your data before doing anything else.'],
            ['title' => 'No shortcuts', 'text' => 'We never bypass passwords, BitLocker or other security.'],
            ['title' => 'No stored keys', 'text' => 'Product keys, passwords and recovery keys never appear in logs or reports.'],
            ['title' => 'Encrypted storage', 'text' => 'Copies of your data are kept on encrypted drives and deleted after delivery.'],
            ['title' => 'GDPR by design', 'text' => 'We process only the data the repair needs, and no longer than necessary.'],
        ],
        'limits_title' => 'Honest about the limits',
        'limits' => 'Software cannot fix physically broken parts, so data recovery can never be guaranteed. We improve the odds by always making a copy first.',
    ],

    'pricing' => [
        'kicker' => 'Rates (incl. 21% VAT)',
        'title' => 'Transparent recovery & repair prices',
        'lead' => 'All prices include 21% VAT and are agreed upfront before work begins. No hidden fees.',
        'items' => [
            ['title' => 'In-Person Diagnosis (Rescue OS)', 'price' => '€30,00', 'text' => 'Read-only hardware & drive check (€0 if you proceed with repair).'],
            ['title' => 'Logical Data Recovery & Backup', 'price' => '€69,00', 'text' => 'Read-only SHA-256 verified file backup from non-booting PCs (physical damage quoted separately).'],
            ['title' => 'Windows 11 Clean Install', 'price' => '€35,00', 'text' => 'Fresh Windows 11 installation with drivers and updates (without data backup).'],
            ['title' => 'Windows 11 Reinstall + Backup', 'price' => '€99,00', 'text' => 'Securing your files first, clean Windows 11 install, and restoring your data.'],
            ['title' => 'SSD Upgrade + Data Migration', 'price' => '€79,00', 'text' => 'Labour and data transfer (excluding hardware/SSD cost).'],
            ['title' => 'On-Site Visit (Almere)', 'price' => '€65,00', 'text' => 'First hour incl. €0 call-out fee inside Almere (€15 per extra 15 min).'],
        ],
    ],

    'status' => [
        'kicker' => 'Status',
        'title' => 'Where are we now?',
        'lead' => 'Shiva Rescue OS is built in stages. Each stage goes into use only after extensive testing on real PCs.',
        'items' => [
            ['title' => 'Release 1: read-only diagnostics', 'text' => 'Bootable read-only diagnostic environment with hardware & drive checks and reporting.', 'when' => 'Active · December 2026', 'state' => 'next'],
            ['title' => 'Release 2 (Stage 1): verified read-only backup', 'text' => 'Consent-gated read-only customer data backup engine with SHA-256 read-back verification.', 'when' => 'Active · December 2026', 'state' => 'next'],
            ['title' => 'Repair and recovery tools', 'text' => 'Guided Windows startup repair, installation and verifiable secure erasure.', 'when' => 'Expected: 2027', 'state' => 'planned'],
            ['title' => 'Remote help', 'text' => 'Through Shiva Remote Support, even when Windows no longer starts.', 'when' => 'Expected: 2028', 'state' => 'planned'],
        ],
        'states' => ['next' => 'Active', 'planned' => 'Next phase'],
        'note' => 'The schedule is indicative and may change.',
    ],

    'faq' => [
        'kicker' => 'FAQ',
        'title' => 'Frequently asked questions',
        'items' => [
            ['q' => 'Can I buy or download Shiva Rescue OS?', 'a' => 'No. Shiva Rescue OS is an in-house environment for Shiva Computers technicians. You benefit from it when we diagnose or repair your PC.'],
            ['q' => 'Can you help with my PC today?', 'a' => 'Yes. We already provide computer maintenance and repair. Shiva Rescue OS makes that process faster, safer and better documented. Get in touch to discuss your situation.'],
            ['q' => 'My drive is encrypted with BitLocker. What now?', 'a' => 'Then we need your BitLocker recovery key, which is often stored in your Microsoft account. We use it only during the repair and never store it. Without the key, the encrypted data cannot be read; that is exactly what BitLocker is for.'],
            ['q' => 'Can you always recover my data?', 'a' => 'No, nobody can guarantee that. When a drive is physically damaged, recovery is sometimes impossible or only possible through a specialist lab. After the diagnosis, we tell you honestly what the chances are.'],
            ['q' => 'Does it work on a Mac?', 'a' => 'No. Shiva Rescue OS is made for Windows laptops and desktops with an Intel or AMD processor. Apple computers and PCs with an ARM processor are not supported.'],
        ],
    ],

    'cta' => [
        'title' => 'PC won\'t start?',
        'text' => 'Get in touch and describe the problem. We will tell you honestly what is possible before you incur any costs.',
        'button' => 'Get in touch',
        'call' => 'Call us',
    ],

    'footer' => [
        'about' => 'Shiva Computers develops software and websites, and provides computer maintenance and repair. Registered with the Dutch Chamber of Commerce (KVK).',
        'main_site' => 'Main website',
        'contact' => 'Contact',
        'privacy' => 'Privacy statement',
        'no_cookies' => 'This site uses no cookies and no tracking.',
        'rights' => 'Shiva Computers',
    ],

    'not_found' => [
        'title' => 'This page does not exist',
        'text' => 'The page you are looking for has moved or never existed.',
        'back' => 'Go to the home page',
    ],
];
