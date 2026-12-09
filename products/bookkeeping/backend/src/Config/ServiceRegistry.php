<?php

declare(strict_types=1);

namespace ScBms\Config;

use ScBms\Controllers;
use ScBms\Framework\Container;
use ScBms\Framework\Database;
use ScBms\Middleware;
use ScBms\Repositories\Interfaces as I;
use ScBms\Repositories\Pdo;
use ScBms\Security\Totp;
use ScBms\Services;

/** Wires every class to its dependencies. One place to swap an implementation. */
final class ServiceRegistry
{
    public static function register(Container $c, Database $db): void
    {
        $c->set(Database::class, fn () => $db);
        self::registerRepositories($c);
        self::registerServices($c, $db);
        self::registerMiddleware($c);
        self::registerControllers($c);
    }

    /** Every repository follows the naming rule Interfaces\IXRepository => Pdo\PdoXRepository. */
    private const REPOSITORIES = [
        'Company', 'Account', 'Journal', 'NumberSequence', 'PeriodLock', 'AuditLog', 'User', 'CompanyUser',
        'Contact', 'Invoice', 'Purchase', 'LoginAttempt', 'BankTransaction', 'WorkHours', 'Document', 'TrustedDevice',
        'BankCategoryRule', 'BankAlertDismissal', 'BankBalance',
    ];

    private static function registerRepositories(Container $c): void
    {
        foreach (self::REPOSITORIES as $name) {
            $class = "ScBms\\Repositories\\Pdo\\Pdo{$name}Repository";
            $c->set("ScBms\\Repositories\\Interfaces\\I{$name}Repository", fn (Container $c) => new $class($c->get(Database::class)));
        }
    }

    private static function registerServices(Container $c, Database $db): void
    {
        $c->set(Services\Interfaces\IJournalService::class, fn (Container $c) => new Services\JournalService(
            $db, $c->get(I\IJournalRepository::class), $c->get(I\IAccountRepository::class),
            $c->get(I\INumberSequenceRepository::class), $c->get(I\IPeriodLockRepository::class), $c->get(I\IAuditLogRepository::class),
        ));
        $c->set(Services\Interfaces\ICompanyService::class, fn (Container $c) => new Services\CompanyService(
            $db, $c->get(I\ICompanyRepository::class), $c->get(I\IAccountRepository::class), $c->get(I\IAuditLogRepository::class), $c->get(I\ICompanyUserRepository::class),
        ));
        $c->set(Services\AuthService::class, fn (Container $c) => new Services\AuthService(
            $c->get(I\IUserRepository::class), $c->get(I\ILoginAttemptRepository::class), new Totp(), static fn (): int => time(), $c->get(I\ITrustedDeviceRepository::class),
        ));
        self::registerBookkeepingServices($c, $db);
        self::registerBank($c, $db);
        self::registerInvoiceExtras($c, $db);
        self::registerRecords($c);
        self::registerOpening($c);
    }

    private static function registerBookkeepingServices(Container $c, Database $db): void
    {
        $journal = fn (Container $c) => $c->get(Services\Interfaces\IJournalService::class);
        $c->set(Services\ContactService::class, fn (Container $c) => new Services\ContactService($c->get(I\IContactRepository::class), $c->get(I\IAuditLogRepository::class)));
        $c->set(Services\InvoiceService::class, fn (Container $c) => new Services\InvoiceService(
            $db, $c->get(I\ICompanyRepository::class), $c->get(I\IContactRepository::class), $c->get(I\IInvoiceRepository::class),
            $c->get(I\INumberSequenceRepository::class), $journal($c),
        ));
        $c->set(Services\PurchaseService::class, fn (Container $c) => new Services\PurchaseService($db, $c->get(I\IPurchaseRepository::class), $journal($c)));
        $c->set(Services\VatService::class, fn (Container $c) => new Services\VatService($c->get(I\ICompanyRepository::class), $c->get(I\IJournalRepository::class), $journal($c), $c->get(I\IPeriodLockRepository::class)));
        $c->set(Services\DashboardService::class, fn (Container $c) => new Services\DashboardService($c->get(I\ICompanyRepository::class), $c->get(I\IJournalRepository::class), $c->get(I\IInvoiceRepository::class)));
    }

    private static function registerMiddleware(Container $c): void
    {
        $c->set(Middleware\AuthenticatedMiddleware::class, fn () => new Middleware\AuthenticatedMiddleware());
        $c->set(Middleware\CsrfMiddleware::class, fn () => new Middleware\CsrfMiddleware());
        $c->set(Middleware\CompanyAccessMiddleware::class, fn (Container $c) => new Middleware\CompanyAccessMiddleware($c->get(I\ICompanyUserRepository::class)));
    }

    private static function registerControllers(Container $c): void
    {
        $c->set(Controllers\AuthController::class, fn (Container $c) => new Controllers\AuthController($c->get(Services\AuthService::class)));
        $c->set(Controllers\CompanyController::class, fn (Container $c) => new Controllers\CompanyController($c->get(Services\Interfaces\ICompanyService::class), $c->get(I\ICompanyUserRepository::class), $c->get(I\ICompanyRepository::class)));
        $c->set(Controllers\ContactController::class, fn (Container $c) => new Controllers\ContactController($c->get(Services\ContactService::class), $c->get(I\IContactRepository::class)));
        $c->set(Controllers\InvoiceController::class, fn (Container $c) => new Controllers\InvoiceController($c->get(Services\InvoiceService::class), $c->get(I\IInvoiceRepository::class), $c->get(I\ICompanyRepository::class), $c->get(Services\CreditNoteService::class), $c->get(Services\InvoiceMailService::class)));
        $c->set(Controllers\PurchaseController::class, fn (Container $c) => new Controllers\PurchaseController($c->get(Services\PurchaseService::class), $c->get(I\IPurchaseRepository::class)));
        $c->set(Controllers\VatController::class, fn (Container $c) => new Controllers\VatController($c->get(Services\VatService::class)));
        $c->set(Controllers\DashboardController::class, fn (Container $c) => new Controllers\DashboardController($c->get(Services\DashboardService::class)));
    }

    private static function registerBank(Container $c, Database $db): void
    {
        $c->set(Services\BankService::class, fn (Container $c) => new Services\BankService(
            $db, $c->get(I\IBankTransactionRepository::class), $c->get(I\IInvoiceRepository::class), $c->get(Services\Interfaces\IJournalService::class),
            $c->get(I\IBankBalanceRepository::class),
        ));
        $c->set(Services\BankLineService::class, fn (Container $c) => new Services\BankLineService(
            $db, $c->get(I\IBankTransactionRepository::class), $c->get(I\IInvoiceRepository::class),
            $c->get(I\IPurchaseRepository::class), $c->get(Services\Interfaces\IJournalService::class),
        ));
        self::registerBankInsights($c);
        $c->set(Controllers\BankController::class, fn (Container $c) => new Controllers\BankController(
            $c->get(Services\BankService::class), $c->get(Services\BankLineService::class), $c->get(I\IBankTransactionRepository::class),
            $c->get(Services\BankAnalyticsService::class), $c->get(Services\BankInsightService::class),
        ));
    }

    private static function registerBankInsights(Container $c): void
    {
        $c->set(Services\BankAnalyticsService::class, fn (Container $c) => new Services\BankAnalyticsService(
            $c->get(I\IBankTransactionRepository::class), $c->get(I\IBankCategoryRuleRepository::class), $c->get(I\IAuditLogRepository::class),
        ));
        $c->set(Services\BankInsightService::class, fn (Container $c) => new Services\BankInsightService(
            $c->get(I\IBankTransactionRepository::class), $c->get(I\IInvoiceRepository::class), $c->get(I\IBankAlertDismissalRepository::class),
            $c->get(I\IBankBalanceRepository::class), $c->get(I\IJournalRepository::class), $c->get(I\IAuditLogRepository::class),
        ));
    }

    private static function registerInvoiceExtras(Container $c, Database $db): void
    {
        $c->set(\ScBms\Mail\IMailer::class, fn () => getenv('APP_ENV') === 'production' ? new \ScBms\Mail\NativeMailer() : new \ScBms\Mail\ArrayMailer());
        $c->set(Services\InvoiceMailService::class, fn (Container $c) => new Services\InvoiceMailService(
            $c->get(I\ICompanyRepository::class), $c->get(I\IInvoiceRepository::class), $c->get(I\IAuditLogRepository::class),
            $c->get(\ScBms\Mail\IMailer::class), getenv('MAIL_FROM') ?: 'facturen@shivacomputers.nl',
        ));
        $c->set(Services\CreditNoteService::class, fn (Container $c) => new Services\CreditNoteService(
            $db, $c->get(I\IInvoiceRepository::class), $c->get(I\INumberSequenceRepository::class), $c->get(Services\Interfaces\IJournalService::class),
        ));
    }

    /** Receipts, hours and year reports. */
    private static function registerRecords(Container $c): void
    {
        $c->set(Services\DocumentService::class, fn (Container $c) => new Services\DocumentService(
            $c->get(I\IDocumentRepository::class), new \ScBms\Documents\DocumentStorage(\ScBms\Documents\DocumentStorage::defaultRoot(dirname(__DIR__, 2))),
            $c->get(I\IAuditLogRepository::class),
        ));
        $c->set(Controllers\DocumentController::class, fn (Container $c) => new Controllers\DocumentController($c->get(Services\DocumentService::class)));
        $c->set(Services\WorkHoursService::class, fn (Container $c) => new Services\WorkHoursService($c->get(I\IWorkHoursRepository::class)));
        $c->set(Controllers\WorkHoursController::class, fn (Container $c) => new Controllers\WorkHoursController($c->get(Services\WorkHoursService::class)));
        $c->set(Services\ReportService::class, fn (Container $c) => new Services\ReportService($c->get(I\IJournalRepository::class), $c->get(I\IWorkHoursRepository::class)));
        $c->set(Controllers\ReportController::class, fn (Container $c) => new Controllers\ReportController($c->get(Services\ReportService::class)));
    }

    /** Opening balance and invoices open on the bookkeeping start date. */
    private static function registerOpening(Container $c): void
    {
        $c->set(Services\OpeningBalanceService::class, fn (Container $c) => new Services\OpeningBalanceService(
            $c->get(I\ICompanyRepository::class), $c->get(I\IAccountRepository::class), $c->get(I\IJournalRepository::class), $c->get(Services\Interfaces\IJournalService::class),
        ));
        $c->set(Controllers\OpeningBalanceController::class, fn (Container $c) => new Controllers\OpeningBalanceController($c->get(Services\OpeningBalanceService::class)));
        $c->set(Services\OpeningInvoiceService::class, fn (Container $c) => new Services\OpeningInvoiceService(
            $c->get(Database::class), $c->get(I\ICompanyRepository::class), $c->get(I\IContactRepository::class), $c->get(I\IInvoiceRepository::class), $c->get(Services\Interfaces\IJournalService::class),
        ));
        $c->set(Controllers\OpeningInvoiceController::class, fn (Container $c) => new Controllers\OpeningInvoiceController($c->get(Services\OpeningInvoiceService::class)));
    }
}
