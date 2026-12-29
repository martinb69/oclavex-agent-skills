# A device that never goes online

The license travels as files. Only the vendor's side reaches Oclavex.

1. **On the device**, the app writes a *request file*: the activation code, the device's fingerprint and, unless the app
   turns it off, the computer's name.
2. **The customer carries it to the vendor** (USB stick, email from another PC). The vendor's operator uploads it on
   the portal's **Offline activation** page and gets a *response file*: a license signed for that one device.
3. **Back on the device**, the app imports the response. It checks Oclavex's signature against the pinned keys and
   refuses a license made for another device, then reads the license from disk at every start, with no network.

The entitlement must allow offline activation; that's a portal setting (the `oclavex-portal-setup` skill). The
code must be one for **Anyone with the code** (security level Anonymous): a device that never goes online can't sign anyone in.

## The response takes a seat

When the operator issues the response file, Oclavex counts the device as an active session: **Licensing →
Activations** shows it, with the lease in the **Lease expires** column (hidden until
turned on) when the response has one, and the seat is held until the lease ends. A response without a lease shows no
lease time on that row, and the seat is held until someone releases it.

A device activated from a file can't give the seat back over the network: `ReleaseSessionAsync()` fails with
`sdk.release_not_possible_here` and the seat stays held. After a test run, or when a device is retired, the vendor
frees the seat: **Release seat…** on that row of the Activations page. Tell the user to ask for that.

## .NET

Copy `code/dotnet/OfflineActivationSample/OfflineLicensing.cs`. It needs the packages
`Revenusion.Oclavex.Client.LicenseConsumer` and `Revenusion.Oclavex.Client.OfflineStore`, and no HTTP package.

**Keep the request file out of the project and the repository.** It carries the activation code, and for an
Anonymous code the code is the credential. Write it to the user's own app data or a temp folder, and add the file
name to `.gitignore` if it can land in a project folder.

**The file also carries the computer's name in clear**, which is personal data; a comment in `OfflineLicensing.cs` leaves
that out. Call `.WithNoDeviceName()` on the request builder, or `.WithDeviceName(name)` with a name the customer chose.

| Step | Call |
|---|---|
| Write the request | `OfflineLicensing.WriteRequestAsync(activationCode, path)` |
| Import the response | `ImportResponseAsync(path)`: a failed result says why (wrong device, bad signature) |
| Use the license, at every start | `AccessLicenseAsync()`, then gate with `UseFeature(license, code)` |
| Report counted usage | `ExportUsageAsync(path)` writes a usage file for the vendor |
| Install the vendor's receipt | `ImportReceiptAsync(path)`: renews the lease and clears the usage it counted |

Construct it with `OclavexTenant.SigningKeys` and a license folder in the user's app data; the SDK keeps the
installed license there, encrypted.

## Usage and the lease

- An offline license can have a **lease**: a date by which the vendor wants to hear from the device again. The
  device reports by the same file trip: usage file out, receipt back.
- Counted uses are kept in a file on the device and survive a restart. Usage counted after the usage file was
  written stays, and goes out with the next report.
- Only on an Evaluation, Sandbox or Staging tenant are licenses time-limited, so an offline license there shows a
  lease even when the vendor set none. On a live tenant, a response without a lease shows none.

## C and C++

The C API imports responses and receipts (`oclavex_import_offline_response_file`,
`oclavex_import_offline_receipt_file`), writes the usage file for the vendor (`oclavex_export_offline_usage`; set
`oclavex_config_set_transaction_store_dir` so counted usage survives a restart), and reads the license from
`oclavex_config_set_license_store_dir`. It doesn't write request files; tell the user that part needs the .NET SDK
or a vendor-side tool.
