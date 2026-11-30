<?php

declare(strict_types=1);

namespace ScBms\Controllers;

use ScBms\Framework\Input;
use ScBms\Framework\Request;
use ScBms\Framework\Response;
use ScBms\Services\AuthService;

final class AuthController
{
    public function __construct(private readonly AuthService $auth)
    {
    }

    public function login(Request $request): Response
    {
        $in = new Input($request->body);
        $email = $in->text('email', maxLength: 190);
        $password = $in->text('password', maxLength: 200);
        $in->throwIfInvalid();
        return Response::json($this->auth->login($request->session, $email, $password));
    }

    public function verifyTotp(Request $request): Response
    {
        $in = new Input($request->body);
        $code = $in->text('code', maxLength: 6);
        $in->throwIfInvalid();
        return Response::json($this->auth->verifyTotp($request->session, $code));
    }

    public function logout(Request $request): Response
    {
        $this->auth->logout($request->session);
        return Response::json(['ok' => true]);
    }
}
