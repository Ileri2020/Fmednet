param(
    [string]$BaseUrl = "https://futuremed-rouge.vercel.app",
    [string]$Name = "FutureMed Pharmacy Desktop Staff"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Net.Http
$base = $BaseUrl.TrimEnd("/")
$baseUri = [Uri]::new("$base/")
if ($baseUri.Scheme -ne "https") {
    throw "Account credentials may only be sent to an HTTPS server."
}
$email = Read-Host "Account email (leave blank for phone-only)"
$phone = Read-Host "Account phone number (leave blank for email-only)"

if ([string]::IsNullOrWhiteSpace($email) -and [string]::IsNullOrWhiteSpace($phone)) {
    throw "Enter an email address or phone number."
}

$securePassword = Read-Host "New account password (8+ characters)" -AsSecureString
$passwordPointer = [IntPtr]::Zero
$plainPassword = $null
$client = $null
$content = $null
$response = $null

try {
    $passwordPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
    $plainPassword = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($passwordPointer)
    if ($plainPassword.Length -lt 8) {
        throw "Password must be at least 8 characters."
    }

    $payload = @{
        name = $Name
        email = $email
        phone = $phone
        password = $plainPassword
        role = "customer"
    } | ConvertTo-Json -Compress

    $client = [System.Net.Http.HttpClient]::new()
    $content = [System.Net.Http.StringContent]::new(
        $payload,
        [System.Text.Encoding]::UTF8,
        "application/json"
    )
    $uri = [Uri]::new("$base/api/auth/register")
    $response = $client.PostAsync($uri, $content).GetAwaiter().GetResult()
    $responseBody = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()

    if (-not $response.IsSuccessStatusCode) {
        $message = "Registration failed with HTTP $([int]$response.StatusCode)."
        try {
            $errorBody = $responseBody | ConvertFrom-Json
            if ($errorBody.error) {
                $message = $errorBody.error
            }
        } catch {
            # Keep the HTTP status when the server does not return JSON.
        }
        throw $message
    }

    $account = $responseBody | ConvertFrom-Json
    Write-Host "Customer account created."
    Write-Host "Name: $($account.name)"
    Write-Host "Account ID: $($account.id)"
    Write-Host "Login: $(if ($account.email) { $account.email } else { $account.phone })"
    Write-Host "After creation, grant this account the staff role in the admin account table, then sign in once in the desktop app."
}
finally {
    if ($passwordPointer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($passwordPointer)
    }
    $plainPassword = $null
    $payload = $null
    if ($content) { $content.Dispose() }
    if ($response) { $response.Dispose() }
    if ($client) { $client.Dispose() }
    if ($securePassword) { $securePassword.Dispose() }
}
