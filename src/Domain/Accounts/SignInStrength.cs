namespace App.Domain.Accounts;

public static class SignInStrength
{
    public static bool IsStrong(SignInMethod method) =>
        method is SignInMethod.PasswordAndSecondFactor or SignInMethod.Passkey;
}
