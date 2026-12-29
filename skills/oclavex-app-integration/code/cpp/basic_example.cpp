// basic_example — the application side of licensing in the fewest lines: activate with an
// activation code, verify the license against the provider's public keys, and read what it
// grants. Activation is anonymous: the application carries no credential, the code is the
// credential. Mirrors dotnet/samples/BasicSample.
//
// Usage:
//   basic_example <tenant-url> <activation-code> <public-key> [<public-key> ...]
//
// A public key is the base64 key alone (one key verifies every license) or <key-id>:<base64-key>.
// The provider rotates its signing keys, and a license names the key that signed it, so a real
// application pins every key the provider publishes, each under its key id.

#include <oclavex.hpp>

#include <cstdint>
#include <ctime>
#include <iomanip>
#include <iostream>
#include <sstream>
#include <string>

namespace {

const char* status_name(oclavex_license_status_t status) {
    switch (status) {
        case OCLAVEX_LICENSE_ACTIVE: return "active";
        case OCLAVEX_LICENSE_GRACE_PERIOD: return "grace-period";
        case OCLAVEX_LICENSE_EXPIRED: return "expired";
        case OCLAVEX_LICENSE_NOT_YET_VALID: return "not-yet-valid";
        case OCLAVEX_LICENSE_VERSION_NOT_SUPPORTED: return "version-not-supported";
        case OCLAVEX_LICENSE_RELEASED_AFTER_MAINTENANCE: return "released-after-maintenance";
        case OCLAVEX_LICENSE_OFFLINE_PERIOD: return "offline-period";
        default: return "invalid";
    }
}

const char* model_name(oclavex_license_model_t model) {
    switch (model) {
        case OCLAVEX_MODEL_TRIAL: return "trial";
        case OCLAVEX_MODEL_PERPETUAL: return "perpetual";
        case OCLAVEX_MODEL_SUBSCRIPTION: return "subscription";
        case OCLAVEX_MODEL_TRY: return "try";
        default: return "invalid";
    }
}

const char* trial_name(oclavex_trial_status_t trial) {
    switch (trial) {
        case OCLAVEX_TRIAL_ACTIVE: return "active";
        case OCLAVEX_TRIAL_EXPIRED: return "expired";
        default: return "none";
    }
}

const char* lease_name(oclavex_lease_status_t lease) {
    switch (lease) {
        case OCLAVEX_LEASE_FRESH: return "fresh";
        case OCLAVEX_LEASE_STALE: return "stale";
        case OCLAVEX_LEASE_STALE_LOCKOUT: return "stale-lockout";
        default: return "unverifiable";
    }
}

// Failures the library handles on its own — a background upload, usage it had to drop — never
// reach the calling code; this is where they surface. It runs on any thread and must not throw.
// OCLAVEX_CALL gives it the library's calling convention whatever the compiler's default is.
void OCLAVEX_CALL on_error(oclavex_status_t status, const char* message, void*) {
    std::cerr << "oclavex (status " << status << "): " << message << '\n';
}

// epoch_seconds: INT64_MIN = absent bound, INT64_MAX = perpetual (see oclavex.hpp).
std::string day(std::int64_t epoch_seconds) {
    if (epoch_seconds == INT64_MIN) return "n/a";
    if (epoch_seconds == INT64_MAX) return "never";

    const std::time_t t = static_cast<std::time_t>(epoch_seconds);
    std::tm tm{};
#if defined(_WIN32)
    gmtime_s(&tm, &t);
#else
    gmtime_r(&t, &tm);
#endif
    std::ostringstream oss;
    oss << std::put_time(&tm, "%Y-%m-%d");
    return oss.str();
}

} // namespace

int main(int argc, char** argv) {
    if (argc < 4) {
        std::cerr << "usage: basic_example <tenant-url> <activation-code> <public-key> [<public-key> ...]\n"
                     "  tenant-url       base URL of the tenant, e.g. https://acme.oclavex.com\n"
                     "  activation-code  issued on the entitlement (portal: entitlement -> Activation Codes)\n"
                     "  public-key       a license-signing public key, base64, or <key-id>:<base64-key>.\n"
                     "                   Pass every key the provider publishes, each with its key id, so a\n"
                     "                   key rotation does not lock out the next license\n"
                     "                   (portal: Settings -> License signing keys -> Copy)\n";
        return 2;
    }

    const std::string tenant_url = argv[1];
    const std::string activation_code = argv[2];

    try {
        oclavex::config cfg;
        // Verifies every license's signature. A base64 key never contains ':', so the first ':' splits
        // a key id from its key.
        for (int i = 3; i < argc; ++i) {
            const std::string arg = argv[i];
            const auto colon = arg.find(':');
            if (colon == std::string::npos)
                cfg.public_key(arg);
            else
                cfg.public_key(arg.substr(0, colon), arg.substr(colon + 1));
        }
        cfg.activation_code(activation_code)
            .server_url(tenant_url)
            .error_callback(on_error);

        oclavex::client client(cfg);

        auto license = client.access_license();   // activates on the first call
        if (!license) {
            std::cerr << "Activation failed: " << oclavex::client::last_error() << '\n';
            return 1;
        }

        std::cout << "Status   " << status_name(license->status())
                  << ", operational: " << (license->is_operational() ? "true" : "false") << '\n'
                  << "Model    " << model_name(license->model())
                  << ", trial: " << trial_name(license->trial_status()) << '\n'
                  << "Valid    " << day(license->period(OCLAVEX_PERIOD_VALID_FROM))
                  << " to " << day(license->period(OCLAVEX_PERIOD_VALID_UNTIL)) << '\n'
                  << "Lease    " << lease_name(license->lease_status())
                  << ", revalidate by " << day(license->period(OCLAVEX_PERIOD_LEASE_EXPIRATION)) << '\n'
                  << "Session  " << license->session_id() << '\n';

        // Inspecting the feature list is free; gating a feature in your code is license->has_feature(code).
        std::cout << "Features\n";
        for (const auto& code : license->feature_codes()) {
            std::cout << "  " << std::left << std::setw(32) << code
                      << " enabled: " << std::setw(5) << (license->has_feature(code) ? "true" : "false")
                      << " value: " << license->feature_value(code).value_or("") << '\n';
        }

        for (const auto& name : license->usage_limit_names()) {
            std::cout << "  " << std::left << std::setw(32) << name
                      << " metered allowance: " << license->usage_limit(name).value_or(0) << '\n';
        }

        // Products and their custom properties are display metadata from the envelope, not a claim to gate on.
        std::cout << "Products\n";
        for (const auto& product : license->products()) {
            std::cout << "  " << std::left << std::setw(32) << product.code << ' ' << product.name << '\n';
            for (const auto& key : license->product_property_keys(product.code)) {
                std::cout << "    " << std::left << std::setw(30) << key
                          << " = " << license->product_property(product.code, key).value_or("") << '\n';
            }
        }

        return license->is_operational() ? 0 : 1;
    } catch (const oclavex::error& e) {
        std::cerr << "FAILED (status " << e.status() << "): " << e.what() << '\n';
        return 1;
    }
}
