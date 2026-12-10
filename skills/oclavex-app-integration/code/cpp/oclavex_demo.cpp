// oclavex_demo — a native C++ application consuming a Oclavex license online
// through liboclavex (the AOT-compiled .NET SDK core behind the C ABI).
//
// The full connected lifecycle, exactly as a shipped native app would run it:
// activate with an activation code, gate on the license, check entitlements,
// record usage locally, optionally consume a server-side metered balance,
// heartbeat, and release the seat on exit.
//
// Usage:
//   oclavex_demo <tenant-url> <activation-code> <base64-public-key>
//                   [--key-id <id>] [--feature <code>] [--metric <name>]
//                   [--store-dir <dir>] [--expect-smoke]
//
// --expect-smoke: assert the exact quota values the repo's online smoke host
// (tests/onlinehost) returns for the first consumption — this is what pins the
// oclavex_quota_status_t struct marshalling field by field in CI. Leave it
// off against a real tenant, whose quota configuration is its own.
//
// Exit code 0 = every step succeeded.

#include <oclavex.hpp>

#include <cstring>
#include <filesystem>
#include <iostream>
#include <string>

namespace {

const char* arg_value(int argc, char** argv, const char* name) {
    for (int i = 3; i < argc - 1; ++i) {
        if (std::strcmp(argv[i], name) == 0)
            return argv[i + 1];
    }
    return nullptr;
}

bool has_flag(int argc, char** argv, const char* name) {
    for (int i = 3; i < argc; ++i) {
        if (std::strcmp(argv[i], name) == 0)
            return true;
    }
    return false;
}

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

} // namespace

int main(int argc, char** argv) {
    if (argc < 4) {
        std::cerr << "usage: oclavex_demo <tenant-url> <activation-code> <base64-public-key>\n"
                     "                       [--key-id <id>] [--feature <code>] [--metric <name>]\n"
                     "                       [--store-dir <dir>]\n";
        return 2;
    }

    const std::string tenant_url = argv[1];
    const std::string activation_code = argv[2];
    const std::string public_key = argv[3];
    const char* key_id = arg_value(argc, argv, "--key-id");
    const char* feature = arg_value(argc, argv, "--feature");
    const char* metric = arg_value(argc, argv, "--metric");
    const char* store_dir = arg_value(argc, argv, "--store-dir");
    const bool expect_smoke = has_flag(argc, argv, "--expect-smoke");

    const auto store_root = store_dir
        ? std::filesystem::path(store_dir)
        : std::filesystem::temp_directory_path() / "oclavex-demo";
    std::filesystem::create_directories(store_root / "license");
    std::filesystem::create_directories(store_root / "transactions");

    try {
        std::cout << "liboclavex " << oclavex::version() << '\n';

        oclavex::config cfg;
        if (key_id)
            cfg.public_key(key_id, public_key);
        else
            cfg.public_key(public_key);
        cfg.activation_code(activation_code)
            .server_url(tenant_url)
            .application_info("oclavex_demo", "1.0.0")
            .license_store_dir((store_root / "license").string())
            .transaction_store_dir((store_root / "transactions").string());

        oclavex::client client(cfg);

        std::cout << "activating against " << tenant_url << " ...\n";
        auto license = client.access_license();
        if (!license) {
            std::cerr << "not licensed: " << oclavex::client::last_error() << '\n';
            return 1;
        }

        std::cout << "  session   " << license->session_id() << '\n'
                  << "  status    " << status_name(license->status()) << '\n'
                  << "  operational " << (license->is_operational() ? "yes" : "no") << '\n';
        for (const auto& code : license->feature_codes())
            std::cout << "  feature   " << code << '\n';
        for (const auto& name : license->usage_limit_names())
            std::cout << "  limit     " << name << " = " << license->usage_limit(name).value_or(0) << '\n';
        for (const auto& product : license->products()) {
            std::cout << "  product   " << product.code << " (" << product.name << ")\n";
            for (const auto& key : license->product_property_keys(product.code))
                std::cout << "    " << key << " = " << license->product_property(product.code, key).value_or("") << '\n';
        }

        if (!license->is_operational()) {
            std::cerr << "license is not operational; refusing to run\n";
            return 1;
        }

        if (expect_smoke) {
            // The smoke host's envelope carries one product with one property: this is the automated
            // check that the nested product dictionary crosses the HTTP contract into the AOT binary.
            if (license->product_property("demo.product", "demo.prop").value_or("") != "demo-value") {
                std::cerr << "SMOKE MISMATCH: product demo.product / demo.prop did not arrive over HTTP\n";
                return 1;
            }
            std::cout << "product property verified against the smoke host\n";
        }

        if (feature) {
            const bool valid = license->has_feature(feature);
            std::cout << "feature check '" << feature << "': " << (valid ? "granted" : "NOT granted") << '\n';
            if (valid) {
                client.report_feature_use_start(feature);
                client.report_feature_use_end(feature);
            }
        }

        if (metric) {
            client.report_asset_usage(metric, 1.0);
            std::cout << "recorded 1.0 of '" << metric << "' locally\n";

            const auto consumed = client.consume(metric, 1.0, "oclavex-demo-consume-1");
            if (!consumed.accepted() || !consumed.status) {
                std::cerr << "consume was not accepted (status " << consumed.native_status << "): "
                          << consumed.message << '\n';
                return 1;
            }
            const auto& quota = *consumed.status;
            std::cout << "consume '" << metric << "': value=" << quota.current_value
                      << " limit=" << quota.tier_limit
                      << " tier='" << quota.tier << "'"
                      << " level=" << quota.level << '\n';

            const auto probe = client.preview_consume(metric, 1.0);
            const auto standing = client.usage_status(metric);
            if (!probe.accepted() || !probe.status || !standing.ok() || !standing.value) {
                std::cerr << "preview or usage status failed: " << probe.message << standing.message << '\n';
                return 1;
            }
            std::cout << "preview accepted; usage-status value=" << standing.value->current_value << '\n';

            if (expect_smoke) {
                // Field-by-field assertions against the smoke host's known answers: this is
                // the automated check that the consumption struct crosses the ABI intact (layout,
                // doubles, int32 enums, and the NUL-terminated fixed char arrays).
                int quota_failures = 0;
                const auto expect = [&quota_failures](bool ok, const char* what) {
                    if (!ok) {
                        std::cerr << "SMOKE MISMATCH: " << what << '\n';
                        ++quota_failures;
                    }
                };
                expect(quota.current_value == 1.0, "consume current_value == 1");
                expect(quota.tier_start == 0.0, "consume tier_start == 0");
                expect(quota.tier_limit == 500.0, "consume tier_limit == 500");
                expect(quota.usage_percentage == 0.2, "consume usage_percentage == 0.2");
                expect(quota.policy == OCLAVEX_QUOTA_POLICY_NOTIFY_ONLY, "consume policy == NOTIFY_ONLY");
                expect(quota.level == OCLAVEX_QUOTA_LEVEL_NORMAL, "consume level == NORMAL");
                expect(std::strcmp(quota.tier, "demo.metric-tier") == 0, "consume tier name");
                expect(consumed.idempotency_key == "oclavex-demo-consume-1", "consume echoes the idempotency key");
                expect(consumed.error_code == 0, "an accepted consume carries no error code");
                expect(probe.status->current_value == 1.0, "preview current_value == 1");
                expect(probe.idempotency_key.empty(), "a preview sends no idempotency key");
                expect(standing.value->current_value == 1.0, "usage-status current_value == 1");
                expect(standing.value->tier_limit == 500.0, "usage-status tier_limit == 500");

                const auto refused = client.consume(metric, 1000.0);
                expect(refused.outcome == oclavex::consumption_outcome::refused, "over the limit is refused");
                expect(refused.native_status == OCLAVEX_E_SERVER_REJECTED, "a refusal is E_SERVER_REJECTED");
                expect(refused.idempotency_key.size() == 32, "the library generates a key when none is given");
                expect(refused.status.has_value() && refused.status->policy == OCLAVEX_QUOTA_POLICY_DENY,
                       "a quota refusal carries the blocking status");

                const auto untracked = client.consume("demo.absent", 1.0);
                expect(untracked.outcome == oclavex::consumption_outcome::refused && untracked.error_code == 2021,
                       "an untracked metric is refused with its problem code (2021)");
                expect(!untracked.status.has_value(), "a refusal by problem response carries no usage status");
                if (quota_failures > 0) {
                    std::cerr << "FAILED: consumption struct did not cross the ABI intact ("
                              << quota_failures << " mismatch(es))\n";
                    return 1;
                }
                std::cout << "consumption struct verified field by field against the smoke host\n";
            }
        }

        if (const auto checked_in = client.check_in(); !checked_in) {
            std::cerr << "check-in failed (status " << checked_in.status << "): " << checked_in.message << '\n';
            return 1;
        }
        std::cout << "checked in (session heartbeat acknowledged)\n";

        // flush() reports the upload's outcome: OK only when the server took the buffered usage.
        if (const auto flushed = client.flush(); !flushed) {
            std::cerr << "usage upload failed, records stay buffered (status " << flushed.status << "): "
                      << flushed.message << '\n';
            return 1;
        }
        std::cout << "usage uploaded and accepted by the server\n";

        if (const auto released = client.release_session(); !released) {
            std::cerr << "release failed (status " << released.status << "): " << released.message << '\n';
            return 1;
        }
        std::cout << "session released\n";
        return 0;
    } catch (const oclavex::error& e) {
        std::cerr << "FAILED (status " << e.status() << "): " << e.what() << '\n';
        return 1;
    }
}
