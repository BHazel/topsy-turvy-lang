import XCTest
@testable import Theatre

/// Tests for the `TopsyTurvyKeywords` list.
final class TopsyTurvyKeywordsTests: XCTestCase {
    /// Tests that the list holds the same keywords as the toolchain.
    ///
    /// The toolchain's keywords are taken from completion, which offers every one of them for an empty document.
    /// Should completion start to filter keywords by context, this test needs another source for them.
    func testKeywordsMatchThoseOfTheToolchain() async {
        let session = TopsyTurvySession()
        await session.open()
        addTeardownBlock {
            await session.close()
        }

        let result = await session.completions(source: "", line: 0, column: 0)

        let toolchainKeywords = result.Items.filter { $0.Kind == "Keyword" }.map(\.Label)
        XCTAssertEqual(TopsyTurvyKeywords.all.map(\.keyword).sorted(), toolchainKeywords.sorted())
    }
}
