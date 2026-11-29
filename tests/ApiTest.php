<?php

declare(strict_types=1);

namespace ShivaAssist\Tests;

use PHPUnit\Framework\TestCase;

final class ApiTest extends TestCase
{
    use TestSupport;

    /** @return array<string, mixed> */
    private static function json(string $body): array
    {
        return json_decode($body, true, 16, JSON_THROW_ON_ERROR);
    }

    public function testHealth(): void
    {
        $response = self::request('GET', '/api/v1/health');

        self::assertSame(200, $response->status);
        self::assertSame('application/json; charset=UTF-8', $response->header('Content-Type'));
        self::assertSame('no-store', $response->header('Cache-Control'));
        self::assertSame('ok', self::json($response->body)['status']);
    }

    public function testLatestStableRelease(): void
    {
        $response = self::request('GET', '/api/v1/releases/latest', ['releases_file' => self::fixture('releases-valid')]);
        $data = self::json($response->body);

        self::assertSame(200, $response->status);
        self::assertSame('shiva.assist.release/1.0', $data['schema']);
        self::assertSame(\ShivaAssist\Releases\Release::API_SCHEMA, $data['schema']);
        self::assertSame('1.2.0', $data['version']);
        self::assertSame('stable', $data['channel']);
        self::assertSame(55574528, $data['sizeBytes']);
        self::assertSame(['nl' => 'Sneller scannen.', 'en' => 'Faster scanning.'], $data['notes']);
        self::assertSame(['x64', 'arm64'], $data['architectures']);
        self::assertSame(64, strlen($data['sha256']));
        self::assertSame('public, max-age=300', $response->header('Cache-Control'));
    }

    public function testPreviewChannel(): void
    {
        $data = self::json(self::request('GET', '/api/v1/releases/latest?channel=preview', ['releases_file' => self::fixture('releases-valid')])->body);

        self::assertSame('1.10.0-preview.1', $data['version']);
        self::assertSame([], (array) $data['notes']);
    }

    public function testNoReleaseIsAProblemDocument(): void
    {
        $response = self::request('GET', '/api/v1/releases/latest');
        $data = self::json($response->body);

        self::assertSame(404, $response->status);
        self::assertSame('application/problem+json; charset=UTF-8', $response->header('Content-Type'));
        self::assertSame(404, $data['status']);
        self::assertSame('No release published', $data['title']);
    }

    public function testUnknownChannelIsABadRequest(): void
    {
        $response = self::request('GET', '/api/v1/releases/latest?channel=nightly');

        self::assertSame(400, $response->status);
        self::assertStringContainsString('stable, preview', $response->body);
    }

    public function testUnknownEndpointIsJsonNotHtml(): void
    {
        $response = self::request('GET', '/api/v1/commands');

        self::assertSame(404, $response->status);
        self::assertStringContainsString('application/problem+json', (string) $response->header('Content-Type'));
    }

    public function testApiIsReadOnly(): void
    {
        foreach (['POST', 'PUT', 'DELETE', 'PATCH'] as $method) {
            $response = self::request($method, '/api/v1/releases/latest');
            self::assertSame(405, $response->status, $method);
            self::assertSame('GET, HEAD', $response->header('Allow'));
            self::assertStringContainsString('read-only', $response->body);
        }
    }
}
