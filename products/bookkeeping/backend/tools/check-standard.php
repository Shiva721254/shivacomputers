<?php

declare(strict_types=1);

// SC-STD-001 check: every function/method/closure body has at most 15 physical lines
// (blank and comment-only lines excluded). Usage: php tools/check-standard.php src tests

require __DIR__ . '/../vendor/autoload.php';

use PhpParser\Node;
use PhpParser\NodeFinder;
use PhpParser\ParserFactory;

const MAX_BODY_LINES = 15;

$parser = (new ParserFactory())->createForHostVersion();
$finder = new NodeFinder();
$violations = 0;

foreach (array_slice($argv, 1) as $dir) {
    $files = new RecursiveIteratorIterator(new RecursiveDirectoryIterator($dir));
    foreach ($files as $file) {
        if ($file->getExtension() !== 'php') {
            continue;
        }
        $violations += checkFile($file->getPathname(), $parser, $finder);
    }
}

echo $violations === 0 ? "SC-STD-001: OK\n" : "SC-STD-001: {$violations} violation(s)\n";
exit($violations === 0 ? 0 : 1);

function checkFile(string $path, $parser, NodeFinder $finder): int
{
    $code = file_get_contents($path);
    $lines = explode("\n", $code);
    $functions = $finder->find($parser->parse($code) ?? [], fn (Node $n) => $n instanceof Node\FunctionLike && $n->getStmts() !== null);
    $count = 0;
    foreach ($functions as $fn) {
        $length = bodyLength($fn, $lines);
        if ($length > MAX_BODY_LINES) {
            echo "{$path}:{$fn->getStartLine()} body has {$length} lines\n";
            $count++;
        }
    }
    return $count;
}

/** @param list<string> $lines */
function bodyLength(Node\FunctionLike $fn, array $lines): int
{
    $stmts = $fn->getStmts();
    if ($stmts === []) {
        return 0;
    }
    $first = $stmts[0]->getStartLine();
    $last = end($stmts)->getEndLine();
    $slice = array_slice($lines, $first - 1, $last - $first + 1);
    $real = array_filter($slice, fn (string $l) => !preg_match('#^\s*($|//|/\*|\*|\*/)#', $l));
    return count($real);
}
