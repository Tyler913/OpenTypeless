import contextlib
import datetime
import io
import json
from pathlib import Path
import tempfile
import unittest
import urllib.error

import check_models

TODAY = datetime.date(2027, 3, 8)


def answer(models):
    return json.dumps({"data": [{"id": model, "expiration_date": date} for model, date in models.items()]}).encode()


class CheckModels(unittest.TestCase):
    def setUp(self):
        self.found = check_models.defaults()
        self.models = {model: None for _, _, model in self.found}

    def run_main(self, get):
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            code = check_models.main(today=TODAY, get=get)
        return code, output.getvalue()

    def test_reads_every_default_of_both_apps_from_the_source(self):
        self.assertEqual(len(self.found), 8)
        for use, _, _ in check_models.DEFAULTS:
            models = {model for found, _, model in self.found if found == use}
            self.assertEqual(len(models), 1, f"the two apps differ: {use} {models}")
            self.assertRegex(models.pop(), r"^[\w.-]+/[\w.:-]+$")
        self.assertEqual(len({model for _, _, model in self.found}), 4)

    def test_a_default_that_moved_in_the_source_is_said_so(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            for path in (check_models.MACOS, check_models.WINDOWS):
                (root / path).parent.mkdir(parents=True)
            # The property has no OpenRouter line of its own: the next one's isn't taken for it.
            (root / check_models.MACOS).write_text(
                'public var defaultSTTModel: String { switch self { default: return "" } }\n'
                'public var defaultChatModel: String { switch self { case .openrouter: return "a/b" } }\n')
            (root / check_models.WINDOWS).write_text("")
            with self.assertRaisesRegex(check_models.Unreadable, "speech-to-text in macos"):
                check_models.defaults(root)

    def test_listed_models_without_an_end_or_with_a_far_one_pass(self):
        self.assertEqual(check_models.problems(self.found, self.models, TODAY), [])
        self.models[self.found[0][2]] = "2027-05-08"
        self.assertEqual(check_models.problems(self.found, self.models, TODAY), [])
        code, output = self.run_main(lambda url: answer(self.models))
        self.assertEqual(code, 0)
        self.assertIn("goes on 2027-05-08", output)

    def test_one_that_goes_within_sixty_days_fails(self):
        model = self.found[0][2]
        for date, when in (("2027-05-07", "in 60 days"), ("2027-05-07T00:00:00Z", "in 60 days"), ("2027-03-08", "today"),
                           ("2027-03-01", "7 days ago")):
            self.models[model] = date
            code, output = self.run_main(lambda url: answer(self.models))
            self.assertEqual(code, 1)
            self.assertEqual(output.count("::error::"), 1)
            self.assertIn(f"{model}, the default for speech-to-text (macOS and Windows), goes on {date[:10]} ({when})", output)

    def test_one_that_is_missing_fails(self):
        gone = self.found[-1][2]
        del self.models[gone]
        code, output = self.run_main(lambda url: answer(self.models))
        self.assertEqual(code, 1)
        self.assertIn(f"{gone}, the default for clean-up backup (macOS and Windows), is not in OpenRouter's model list", output)

    def test_a_model_may_be_in_either_list(self):
        speech = {model: None for use, _, model in self.found if use.startswith("speech")}
        others = {model: None for model in self.models if model not in speech}
        code, _ = self.run_main(lambda url: answer(speech if "transcription" in url else others))
        self.assertEqual(code, 0)

    def test_a_failed_check_is_not_a_retired_model(self):
        def unreachable(url):
            raise check_models.Unreachable("no network")
        code, output = self.run_main(unreachable)
        self.assertEqual(code, 0)
        self.assertIn("::warning::Not checked", output)
        self.assertNotIn("::error::", output)
        for body in (b"<html>", b"{}", b'{"data": []}', b'{"data": [1]}', b'[]'):
            code, output = self.run_main(lambda url: body)
            self.assertEqual(code, 2, body)
            self.assertIn("says nothing about the models", output)

    def test_fetching_tries_again_and_tells_trouble_from_a_list_that_moved(self):
        def failing(errors):
            waits = []
            def open_url(url, timeout):
                error = errors.pop(0)
                if error:
                    raise error
                return io.BytesIO(b"body")
            return lambda: check_models.fetch("https://x/models", open_url=open_url, sleep=waits.append), waits

        def status(code):
            return urllib.error.HTTPError("https://x/models", code, "", {}, None)

        get, waits = failing([urllib.error.URLError("no route"), status(503), None])
        self.assertEqual(get(), b"body")
        self.assertEqual(waits, [20, 40])
        get, _ = failing([TimeoutError("timed out"), status(429), ConnectionResetError()])
        self.assertRaises(check_models.Unreachable, get)
        get, waits = failing([status(404)])
        self.assertRaises(check_models.Unreadable, get)
        self.assertEqual(waits, [])


if __name__ == "__main__":
    unittest.main()
