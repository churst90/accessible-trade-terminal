# Pine parser fixtures

The `bank/` folder holds the 15 Pine Script conformance-bank scripts that were
written for the Accessible Trade Terminal. Each file keeps its original
`//@version=6` line and has the project licence notice on line 2:

    // Written for the Accessible Trade Terminal's Pine bank. SPDX-License-Identifier: GPL-3.0-or-later

They are licensed under GPL-3.0-or-later, as is the rest of this repository.
The parser tests also parse the harness self-test script at
`AccessibleTrader.Tests/Fixtures/PineBank/harness-selftest/script.pine`.
