<?php

declare(strict_types=1);

namespace ShivaAssist\Controllers;

use ShivaAssist\Http\Request;
use ShivaAssist\Http\Response;
use ShivaAssist\Releases\Release;
use ShivaAssist\Releases\ReleaseRepository;

/**
 * Public, read-only API v1. The desktop application uses it to check for updates.
 * It never accepts commands: per the architecture (SC-SA-PRA section 8.4), the server
 * may inform the client but cannot instruct it.
 */
final class ApiController
{
    public const VERSION = '1.0.0';

    public function __construct(private readonly ReleaseRepository $releases)
    {
    }

    public function health(): Response
    {
        return Response::json(['status' => 'ok', 'service' => 'shiva-assist-site', 'apiVersion' => self::VERSION])
            ->withHeader('Cache-Control', 'no-store');
    }

    public function latestRelease(Request $request): Response
    {
        $channel = $request->query('channel', 'stable');
        if (!in_array($channel, Release::CHANNELS, true)) {
            return Response::problem(400, 'Unknown channel', 'Use one of: ' . implode(', ', Release::CHANNELS) . '.');
        }

        $release = $this->releases->latest($channel);
        if ($release === null) {
            return Response::problem(404, 'No release published', sprintf('No %s release of Shiva Assist has been published yet.', $channel))
                ->withHeader('Cache-Control', 'public, max-age=300');
        }

        // Public API contract shiva.assist.release/1.0; see docs/RELEASE-DISTRIBUTION.md.
        return Response::json(['schema' => Release::API_SCHEMA] + $release->toArray())
            ->withHeader('Cache-Control', 'public, max-age=300');
    }
}
