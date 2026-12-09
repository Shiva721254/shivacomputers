<?php

declare(strict_types=1);

namespace ScBms\Config;

use FastRoute\RouteCollector;
use ScBms\Controllers\AuthController;
use ScBms\Controllers\CompanyController;
use ScBms\Controllers\ContactController;
use ScBms\Controllers\DashboardController;
use ScBms\Controllers\InvoiceController;
use ScBms\Controllers\PurchaseController;
use ScBms\Controllers\BankController;
use ScBms\Controllers\DocumentController;
use ScBms\Controllers\ReportController;
use ScBms\Controllers\WorkHoursController;
use ScBms\Controllers\OpeningBalanceController;
use ScBms\Controllers\OpeningInvoiceController;
use ScBms\Controllers\VatController;
use ScBms\Framework\Route;
use ScBms\Middleware\AuthenticatedMiddleware;
use ScBms\Middleware\CompanyAccessMiddleware;
use ScBms\Middleware\CsrfMiddleware;

/** All API routes. Routes below /api/companies/{companyId} need login (password + 2FA), a CSRF token on changes and company membership. */
final class RouteTable
{
    public static function register(RouteCollector $r): void
    {
        $user = [AuthenticatedMiddleware::class, CsrfMiddleware::class];
        $company = [...$user, CompanyAccessMiddleware::class];

        $r->addRoute('POST', '/api/auth/login', new Route(AuthController::class, 'login'));
        $r->addRoute('POST', '/api/auth/totp', new Route(AuthController::class, 'verifyTotp'));
        $r->addRoute('POST', '/api/auth/logout', new Route(AuthController::class, 'logout', $user));
        $r->addRoute('GET', '/api/companies', new Route(CompanyController::class, 'listMine', $user));
        $r->addRoute('POST', '/api/companies', new Route(CompanyController::class, 'create', $user));
        $r->addGroup('/api/companies/{companyId:\d+}', static fn (RouteCollector $r) => self::companyRoutes($r, $company));
        $r->addGroup('/api/companies/{companyId:\d+}/bank', static fn (RouteCollector $r) => self::bankRoutes($r, $company));
        $r->addGroup('/api/companies/{companyId:\d+}', static fn (RouteCollector $r) => self::documentRoutes($r, $company));
        $r->addGroup('/api/companies/{companyId:\d+}/hours', static fn (RouteCollector $r) => self::hourRoutes($r, $company));
        $r->addGroup('/api/companies/{companyId:\d+}/reports', static fn (RouteCollector $r) => self::reportRoutes($r, $company));
        $r->addGroup('/api/companies/{companyId:\d+}/opening-balance', static fn (RouteCollector $r) => self::openingBalanceRoutes($r, $company));
    }

    /** @param list<class-string> $company */
    private static function companyRoutes(RouteCollector $r, array $company): void
    {
        $r->addRoute('GET', '/dashboard', new Route(DashboardController::class, 'show', $company));
        $r->addRoute('GET', '/contacts', new Route(ContactController::class, 'index', $company));
        $r->addRoute('POST', '/contacts', new Route(ContactController::class, 'create', $company));
        $r->addRoute('GET', '/invoices', new Route(InvoiceController::class, 'index', $company));
        $r->addRoute('GET', '/invoices/{invoiceId:\\d+}', new Route(InvoiceController::class, 'show', $company));
        $r->addRoute('POST', '/invoices', new Route(InvoiceController::class, 'issue', $company));
        $r->addRoute('POST', '/invoices/{invoiceId:\\d+}/credit', new Route(InvoiceController::class, 'credit', $company));
        $r->addRoute('POST', '/invoices/{invoiceId:\\d+}/send', new Route(InvoiceController::class, 'send', $company));
        $r->addRoute('GET', '/settings', new Route(CompanyController::class, 'show', $company));
        $r->addRoute('PUT', '/settings', new Route(CompanyController::class, 'updateSettings', $company));
        $r->addRoute('GET', '/purchases', new Route(PurchaseController::class, 'index', $company));
        $r->addRoute('POST', '/purchases', new Route(PurchaseController::class, 'book', $company));
        $r->addRoute('GET', '/vat', new Route(VatController::class, 'show', $company));
        $r->addRoute('POST', '/vat/filed', new Route(VatController::class, 'markFiled', $company));
    }

    /** @param list<class-string> $company */
    private static function openingBalanceRoutes(RouteCollector $r, array $company): void
    {
        $r->addRoute('GET', '', new Route(OpeningBalanceController::class, 'show', $company));
        $r->addRoute('PUT', '', new Route(OpeningBalanceController::class, 'save', $company));
        $r->addRoute('GET', '/invoices', new Route(OpeningInvoiceController::class, 'index', $company));
        $r->addRoute('POST', '/invoices', new Route(OpeningInvoiceController::class, 'add', $company));
    }

    /** @param list<class-string> $company */
    private static function bankRoutes(RouteCollector $r, array $company): void
    {
        $r->addRoute('GET', '', new Route(BankController::class, 'index', $company));
        $r->addRoute('POST', '/import', new Route(BankController::class, 'import', $company));
        $r->addRoute('GET', '/analytics', new Route(BankController::class, 'analytics', $company));
        $r->addRoute('PUT', '/categories', new Route(BankController::class, 'setCategory', $company));
        $r->addRoute('GET', '/alerts', new Route(BankController::class, 'alerts', $company));
        $r->addRoute('POST', '/alerts/dismiss', new Route(BankController::class, 'dismissAlert', $company));
        $r->addRoute('GET', '/forecast', new Route(BankController::class, 'forecast', $company));
        $r->addRoute('POST', '/{lineId:\d+}/expense', new Route(BankController::class, 'bookExpense', $company));
        $r->addRoute('POST', '/{lineId:\d+}/match', new Route(BankController::class, 'matchInvoice', $company));
        $r->addRoute('POST', '/{lineId:\d+}/ignore', new Route(BankController::class, 'ignore', $company));
    }

    /** @param list<class-string> $company */
    private static function reportRoutes(RouteCollector $r, array $company): void
    {
        $r->addRoute('GET', '/profit-loss', new Route(ReportController::class, 'profitAndLoss', $company));
        $r->addRoute('GET', '/balance-sheet', new Route(ReportController::class, 'balanceSheet', $company));
        $r->addRoute('GET', '/journal', new Route(ReportController::class, 'journal', $company));
        $r->addRoute('GET', '/income-tax', new Route(ReportController::class, 'incomeTax', $company));
    }

    /** @param list<class-string> $company */
    private static function hourRoutes(RouteCollector $r, array $company): void
    {
        $r->addRoute('GET', '', new Route(WorkHoursController::class, 'index', $company));
        $r->addRoute('POST', '', new Route(WorkHoursController::class, 'add', $company));
        $r->addRoute('DELETE', '/{hourId:\\d+}', new Route(WorkHoursController::class, 'delete', $company));
    }

    /** @param list<class-string> $company */
    private static function documentRoutes(RouteCollector $r, array $company): void
    {
        $r->addRoute('POST', '/purchases/{purchaseId:\\d+}/document', new Route(DocumentController::class, 'attachToPurchase', $company));
        $r->addRoute('GET', '/documents/{documentId:\\d+}', new Route(DocumentController::class, 'show', $company));
    }
}
