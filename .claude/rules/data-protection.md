---
paths:
  - "**/*.Data/**"
  - "**/*Encrypt*/**"
  - "**/Program.cs"
  - "**/appsettings*.json"
---

## Data protection: encryption at rest and bootstrap secrets

- **Encrypt sensitive fields at rest** (credentials, API secrets, SMTP passwords, tokens, personal data such as spam/block lists or notification payloads) with an authenticated or at least IV-randomized scheme: **AES with a random IV per encrypted value**, never a fixed IV. Why: a fixed IV makes equal plaintexts produce equal ciphertexts. Apply it in one place (an EF Core value converter or a dedicated provider) so each field opts in explicitly, and list the encrypted fields in the project docs.
- **The encryption key is configuration, never code.** Supply it by environment variable or secret store; the key that encrypted the data must be the key that reads it. Copying ciphertext between databases only works where the key is the same.
- **Migrating the encryption format** (e.g. a new IV scheme) is temporary tooling: run it as a startup step controlled by a setting for hosts with no command line, make it re-runnable (finished surfaces report skipped), roll back all of a surface on failure, log one line per surface, fail the start (critical log) when it fails, and **back up the database first**. Switch the setting off once it has succeeded and remove the tooling when every environment has migrated.
- **The first administrator of a new database:** a new database has no admin user and no script may hold a password. Use a bootstrap step at startup:
  - Settings for user name, email and password; supply the password as an environment variable (`Section__Bootstrap__Password`), never in a committed file; remove the settings after the first start.
  - It creates the FIRST user only. When any user exists it does nothing, so a setting left in place cannot add an account or reset a password later.
  - The role must already exist. A partly filled setting, a missing role or a password Identity refuses stops the start with a critical log line that never repeats the password.
  - Do not use seed data with a well-known password on any host a visitor can reach.
- **Never log, echo or commit secrets or decrypted values.**
