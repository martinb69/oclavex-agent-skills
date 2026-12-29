# C and C++

The C library (`liboclavex`, a 0.x preview) is **not available for public download yet**, so don't search for one. Build it from a
checkout of the SDK repository, as `cpp/README.md` there says: look for the checkout beside the app (it has the folders `cpp/`
and `dotnet/capi/`), then ask the user where theirs is. A user without access to it can't use the C library yet: say so, and
let them choose to wait or to use REST ([rest.md](rest.md)). Don't write your own REST client in C or C++ unless they
choose it. `oclavex.h` is a plain C header (`stdint.h`, `extern "C"`), usable from C
and from any C++ version. The header-only RAII wrapper `oclavex.hpp` over the same calls needs **C++17**; on an older
C++ standard, call the C functions directly. The examples are in `code/cpp/` (`basic_example.cpp`,
`oclavex_demo.cpp`); they use the wrapper. The library is built for `linux-x64` and `win-x64`.

## What the C API covers

| Part | Available |
|---|---|
| Connect, activation (code, email), verify, gate, release | yes |
| Metering: consume, preview, usage status, report usage | yes |
| Offline: import a response or a receipt, write the usage file (`oclavex_export_offline_usage`) | yes; writing request files is not |
| Plans and plan changes, ratings and feedback, sign-in flows, tries, YubiKey | **no** |

For a part marked no, tell the user it isn't available in C/C++. Don't write REST calls of your own instead: those
calls need the license token, which liboclavex doesn't hand out, and a second activation to get one takes another
seat or retires the library's token.

## Settings

The C API reads no config file: the app passes everything by function call. Generate one header per environment
and pick it at compile time:

```c
/* oclavex_settings.h - Managed by the oclavex-app-integration skill (connect.md). */
#if defined(OCLAVEX_ENV_PRODUCTION)
#  include "oclavex_settings.production.h"
#elif defined(OCLAVEX_ENV_SANDBOX)
#  include "oclavex_settings.sandbox.h"
#elif defined(OCLAVEX_ENV_CI)
#  include "oclavex_settings.ci.h"
#else
#  error "Define OCLAVEX_ENV_PRODUCTION, OCLAVEX_ENV_SANDBOX or OCLAVEX_ENV_CI"
#endif
```

```c
/* oclavex_settings.sandbox.h - Managed by the oclavex-app-integration skill (connect.md). Public values only. */
#define OCLAVEX_TENANT_URL "https://acme-sandbox.oclavex.com/"
static const struct { const char *key_id; const char *key; } OCLAVEX_SIGNING_KEYS[] = {
    { "<key id>", "MIIBCgKCAQEA..." },
};
```

In CMake, Release defines `OCLAVEX_ENV_PRODUCTION`, other configurations `OCLAVEX_ENV_SANDBOX`, and CI passes
`-DOCLAVEX_ENV=CI`:

```cmake
set(OCLAVEX_ENV "" CACHE STRING "Production, Sandbox or CI; empty picks by configuration")
if(OCLAVEX_ENV)
  string(TOUPPER "${OCLAVEX_ENV}" _oclavex_env)
  target_compile_definitions(app PRIVATE OCLAVEX_ENV_${_oclavex_env})
else()
  target_compile_definitions(app PRIVATE
    $<IF:$<CONFIG:Release>,OCLAVEX_ENV_PRODUCTION,OCLAVEX_ENV_SANDBOX>)
endif()
```

## The calls

1. `oclavex_config_create()`, then `oclavex_config_set_server_url(config, OCLAVEX_TENANT_URL)`.
2. `oclavex_config_add_public_key(config, key_id, key)` once per entry of `OCLAVEX_SIGNING_KEYS`. Always pass the
   key id: mixing a NULL id with named keys returns `OCLAVEX_E_CONFIG`. `code/cpp/basic_example.cpp` takes every key as
   `<key-id>:<base64-key>` on its command line and pins each under its id.
3. `oclavex_config_set_activation_code(config, code)` with the customer's code.
   `oclavex_config_set_activation_email` for the email flow.
4. `oclavex_config_set_license_store_dir` and `oclavex_config_set_transaction_store_dir` to folders in the user's
   app data, so the license and unsent usage survive a restart.
5. `oclavex_config_set_log_callback(config, OCLAVEX_LOG_WARNING, callback, user_data)`, and
   `oclavex_config_set_error_callback` for failures in background work. Keep callbacks fast and thread-safe.
6. `oclavex_client_create(config, &client)`; the config can be destroyed afterwards.
7. `oclavex_access_license(client, timeout_ms, &license)`: `OCLAVEX_E_NOT_LICENSED` and `OCLAVEX_E_NOT_OPERATIONAL`
   (a stored license that has ended, lost its lease or doesn't cover this build) are statuses, with the reason in
   `oclavex_last_error_message()`. Destroy each license handle.
8. Gate with `oclavex_license_is_operational(license)` and `oclavex_license_feature_is_valid(license, code)`;
   values with `oclavex_license_feature_value`, allowances with `oclavex_license_usage_limit`.
9. Metering: `oclavex_consume` writes the key it sent to `out_consumption->idempotency_key`; after
   `OCLAVEX_E_NETWORK`, `OCLAVEX_E_TIMEOUT` or `OCLAVEX_E_SERVER_UNAVAILABLE`, retry the same usage with that key.
   `OCLAVEX_E_SERVER_REJECTED` is a refusal: don't do the work. See [../metering.md](../metering.md).
10. `oclavex_refresh_license` after a plan change; `oclavex_release_session` to release the license (after every
    test run). It returns a status only, so don't tell the user that the seat is free: say
    [when it will be](../activation.md#when-the-seat-is-free-again); `oclavex_client_destroy` on exit, which flushes usage. A license imported from an offline response
    file can't give its seat back: the release returns `OCLAVEX_E_RELEASE_NOT_POSSIBLE_HERE`, the license keeps
    working, and the user asks the vendor to free the seat.
