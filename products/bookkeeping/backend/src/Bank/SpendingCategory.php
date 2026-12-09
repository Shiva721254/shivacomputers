<?php

declare(strict_types=1);

namespace ScBms\Bank;

/**
 * Spending categories for bank payments. Fixed list so they can be translated and compared;
 * "uncategorised" is never stored, it is what a payee has until it gets a rule or a guess.
 */
enum SpendingCategory: string
{
    case SoftwareHosting = 'software_hosting';
    case TelecomInternet = 'telecom_internet';
    case Hardware = 'hardware';
    case OfficeSupplies = 'office_supplies';
    case VehicleTravel = 'vehicle_travel';
    case Marketing = 'marketing';
    case Education = 'education';
    case Insurance = 'insurance';
    case BankFees = 'bank_fees';
    case Taxes = 'taxes';
    case FoodGroceries = 'food_groceries';
    case HousingUtilities = 'housing_utilities';
    case MediaEntertainment = 'media_entertainment';
    case Private = 'private';
    case Other = 'other';
    case Uncategorised = 'uncategorised';
}
