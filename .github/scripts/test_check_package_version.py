import unittest

from check_package_version import ensure_forward, published_versions, version_key


class PackageVersionTests(unittest.TestCase):
    def test_release_outweighs_prerelease(self):
        self.assertGreater(version_key("2.0.0"), version_key("2.0.0-preview.20"))

    def test_numeric_suffixes(self):
        self.assertGreater(version_key("2.0.0-preview.10"), version_key("2.0.0-preview.2"))

    def test_hyphen_is_not_an_identifier_separator(self):
        self.assertNotEqual(version_key("2.0.0-preview-1"), version_key("2.0.0-preview.1"))

    def test_nuget_case_insensitive_identity(self):
        self.assertEqual(version_key("2.0.0-Preview.1"), version_key("2.0.0-preview.1"))

    def test_feed_and_tags_combined(self):
        versions = published_versions('{"versions":["2.0.0","2.1.0-preview.1"]}',
                                      "a" * 40 + "\trefs/tags/v2.1.0\n")
        self.assertEqual(ensure_forward("2.1.1", versions), "2.1.0")
        with self.assertRaises(ValueError):
            ensure_forward("2.1.0", versions)

    def test_feed_unavailable_or_invalid_is_not_first_release(self):
        for feed in ("{}", '{"versions":[]}', '{"versions":[null]}', '{"versions":["invalid"]}', "not JSON"):
            with self.subTest(feed=feed), self.assertRaises(ValueError):
                published_versions(feed, "")

    def test_bad_tags_are_not_ignored(self):
        with self.assertRaises(ValueError):
            published_versions('{"versions":["2.0.0"]}', "bad tag data")
