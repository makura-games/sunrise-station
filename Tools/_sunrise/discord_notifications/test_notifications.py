import tempfile
import unittest
from datetime import UTC, datetime, timedelta
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock, patch

import requests

from discord_notifications.config import load_config
from discord_notifications.deliver import (
    collect,
    deliver_pending,
    enqueue,
    trusted_pull_request,
    verify_pull_request_event,
)
from discord_notifications.formatting import format_event
from discord_notifications.state import (
    ARTIFACTS,
    prune,
    restore,
    snapshots,
    trim_history,
)
from discord_notifications.transport import (
    DiscordDeliveryUncertainError,
    send_message,
)


CONFIG = load_config(Path(__file__).with_name("config.toml"))


class FakeGitHub:
    root = "/repos/example/repository"
    repository = "example/repository"

    def __init__(self, artifacts, runs, jobs=None, documents=None):
        self.artifacts = artifacts
        self.runs = runs
        self.jobs = jobs or []
        self.documents = documents or {}
        self.deleted = []

    def json(self, method, path, **kwargs):
        if path == self.root:
            return {"default_branch": "master"}
        if method == "DELETE" and "/actions/artifacts/" in path:
            self.deleted.append(int(path.rsplit("/", 1)[-1]))
            return None
        if "/actions/runs/" in path:
            return self.runs[int(path.rsplit("/", 1)[-1])]
        raise AssertionError((method, path, kwargs))

    def pages(self, path, key=None, **params):
        if path.endswith("/actions/artifacts"):
            yield from [
                item for item in self.artifacts if item["name"] == params["name"]
            ]
            return
        if path.endswith("/jobs"):
            yield from self.jobs
            return
        raise AssertionError((path, key, params))

    def artifact_json(self, artifact_id, filename):
        if artifact_id in self.documents:
            return self.documents[artifact_id]
        artifact_data = next(
            item for item in self.artifacts if item["id"] == artifact_id
        )
        return state_document(
            artifact_data["workflow_run"]["id"],
            artifact_data["workflow_run"].get("run_attempt", 1),
        )


def state_document(run_id, run_attempt):
    return {
        "version": 1,
        "cursor": "2026-09-12T00:00:00Z",
        "seen": {},
        "pending": {},
        "commit_comments": {},
        "messages": {},
        "checkpoint": {"run_id": run_id, "run_attempt": run_attempt},
    }


def artifact(identifier, name, run_id, created_at, run_attempt=None):
    result = {
        "id": identifier,
        "name": name,
        "created_at": created_at,
        "expired": False,
        "workflow_run": {"id": run_id, "head_branch": "master"},
    }
    if run_attempt is not None:
        result["workflow_run"]["run_attempt"] = run_attempt
    return result


def run(identifier, created_at, conclusion="success", run_attempt=1):
    return {
        "id": identifier,
        "created_at": created_at,
        "run_attempt": run_attempt,
        "workflow_id": 10,
        "head_repository": {"full_name": "example/repository"},
        "event": "workflow_run",
        "conclusion": conclusion,
    }


class StateTests(unittest.TestCase):
    @patch("discord_notifications.state.HISTORY_LIMIT", 2)
    def test_history_is_bounded_and_keeps_recent_records(self):
        document = {
            "messages": {"old": ["1"], "middle": ["2"], "new": ["3"]},
            "commit_comments": {
                "old": "2026-09-10T00:00:00Z",
                "new": "2026-09-12T00:00:00Z",
                "middle": "2026-09-11T00:00:00Z",
            },
        }

        trim_history(document)

        self.assertEqual(list(document["messages"]), ["middle", "new"])
        self.assertEqual(set(document["commit_comments"]), {"middle", "new"})

    def test_snapshots_use_run_time_and_prefer_final_state(self):
        github = FakeGitHub(
            [
                artifact(900, ARTIFACTS[0], 1, "2026-09-12T00:00:01Z"),
                artifact(100, ARTIFACTS[1], 2, "2026-09-12T00:01:02Z"),
                artifact(950, ARTIFACTS[0], 2, "2026-09-12T00:01:01Z"),
            ],
            {
                1: run(1, "2026-09-12T00:00:00Z"),
                2: run(2, "2026-09-12T00:01:00Z"),
            },
        )

        result = snapshots(github, {"workflow_id": 10})

        self.assertEqual(result[0]["id"], 100)
        self.assertEqual(result[0]["name"], ARTIFACTS[1])

    def test_snapshots_keep_attempt_from_each_artifact_checkpoint(self):
        github = FakeGitHub(
            [
                artifact(200, ARTIFACTS[1], 7, "2026-09-12T00:01:00Z"),
                artifact(100, ARTIFACTS[1], 7, "2026-09-12T00:02:00Z"),
            ],
            {7: run(7, "2026-09-12T00:00:00Z", run_attempt=2)},
            documents={
                200: state_document(7, 1),
                100: state_document(7, 2),
            },
        )

        result = snapshots(github, {"workflow_id": 10})

        self.assertEqual(
            [(item["id"], item["_run_attempt"]) for item in result],
            [(100, 2), (200, 1)],
        )

    def test_restore_refuses_ambiguous_pre_send_snapshot(self):
        github = FakeGitHub(
            [artifact(1, ARTIFACTS[0], 2, "2026-09-12T00:01:01Z")],
            {2: run(2, "2026-09-12T00:01:00Z")},
            jobs=[
                {
                    "steps": [
                        {"name": "Отправить очередь в Discord", "conclusion": "success"}
                    ]
                }
            ],
        )
        with tempfile.TemporaryDirectory() as directory:
            with self.assertRaisesRegex(RuntimeError, "повтор запрещён"):
                restore(
                    github,
                    {"id": 3, "run_attempt": 1, "workflow_id": 10},
                    Path(directory) / "state.json",
                    24,
                )

    def test_restore_rejects_checkpoint_from_another_attempt(self):
        github = FakeGitHub(
            [
                artifact(
                    1,
                    ARTIFACTS[1],
                    2,
                    "2026-09-12T00:01:01Z",
                    run_attempt=2,
                )
            ],
            {2: run(2, "2026-09-12T00:01:00Z", run_attempt=2)},
            documents={1: state_document(2, 1)},
        )

        with tempfile.TemporaryDirectory() as directory:
            with self.assertRaisesRegex(RuntimeError, "другому запуску или попытке"):
                restore(
                    github,
                    {"id": 3, "run_attempt": 1, "workflow_id": 10},
                    Path(directory) / "state.json",
                    24,
                )

    def test_prune_deletes_old_runs_instead_of_low_artifact_ids(self):
        artifacts = [
            artifact(700, ARTIFACTS[0], 1, "2026-09-12T00:00:01Z"),
            artifact(800, ARTIFACTS[0], 2, "2026-09-12T00:01:01Z"),
            artifact(900, ARTIFACTS[0], 3, "2026-09-12T00:02:01Z"),
            artifact(100, ARTIFACTS[0], 4, "2026-09-12T00:03:01Z"),
            artifact(50, ARTIFACTS[1], 4, "2026-09-12T00:03:02Z"),
        ]
        github = FakeGitHub(
            artifacts,
            {
                number: run(number, f"2026-09-12T00:0{number - 1}:00Z")
                for number in range(1, 5)
            },
        )

        prune(github, {"workflow_id": 10, "id": 4}, 50)

        self.assertEqual(github.deleted, [700])


class DeliveryTests(unittest.TestCase):
    @patch("discord_notifications.deliver.split_message")
    @patch("discord_notifications.deliver.format_event")
    def test_edit_without_message_id_is_not_published(self, format_event_mock, split_mock):
        message = {"embeds": [{"title": "PR"}]}
        format_event_mock.return_value = (message, "pull_request/edited · #1")
        split_mock.return_value = [message]
        state = SimpleNamespace(
            github=SimpleNamespace(repository="example/repository"),
            data={"messages": {}, "pending": {}},
        )
        log = Mock()

        enqueue(
            state,
            "run:1",
            "pull_request_target",
            {
                "action": "edited",
                "repository": {"full_name": "example/repository"},
                "pull_request": {"number": 1},
            },
            CONFIG,
            log,
        )

        self.assertEqual(state.data["pending"], {})
        self.assertIn("исходное сообщение", log.call_args.args[0])

    @patch("discord_notifications.deliver.send_message")
    def test_uncertain_result_disables_automatic_retry(self, send_message_mock):
        send_message_mock.side_effect = DiscordDeliveryUncertainError("timeout")
        item = {
            "message": {"embeds": []},
            "explanation": "test",
            "created_at": "2026-09-12T00:00:00Z",
        }
        state = SimpleNamespace(
            data={"pending": {"run:1": item}},
            save=Mock(),
        )

        with patch.dict("os.environ", {"DISCORD_EVENTS_WEBHOOK": "set"}):
            failures = deliver_pending(state, CONFIG, Mock(), float("inf"))

        self.assertEqual(failures, 1)
        self.assertTrue(item["retry"]["manual"])
        state.save.assert_called_once()

    @patch("discord_notifications.deliver.send_message")
    def test_uncertain_message_waits_for_manual_retry(self, send_message_mock):
        state = SimpleNamespace(
            data={
                "pending": {
                    "run:1": {
                        "message": {"embeds": []},
                        "explanation": "test",
                        "created_at": "2026-09-12T00:00:00Z",
                        "retry": {"manual": True},
                    }
                }
            },
            save=Mock(),
        )

        with patch.dict("os.environ", {"DISCORD_EVENTS_WEBHOOK": "set"}):
            failures = deliver_pending(state, CONFIG, Mock(), float("inf"))

        self.assertEqual(failures, 0)
        send_message_mock.assert_not_called()

    def test_comment_title_does_not_repeat_repository_name(self):
        account = {
            "login": "user",
            "type": "User",
            "html_url": "https://github.com/user",
        }
        message, _ = format_event(
            "issue_comment",
            {
                "action": "created",
                "repository": {"full_name": "example/repository"},
                "sender": account,
                "issue": {
                    "number": 1,
                    "title": "Issue",
                    "body": "Body",
                    "html_url": "https://github.com/example/repository/issues/1",
                    "user": account,
                    "labels": [],
                },
                "comment": {
                    "id": 2,
                    "body": "Comment",
                    "html_url": "https://github.com/example/repository/issues/1#issuecomment-2",
                    "user": account,
                },
            },
            CONFIG,
        )

        self.assertNotIn("[repository]", message["embeds"][0]["title"])


    @staticmethod
    def api(objects):
        def request(_method, path):
            data = objects.get(path)
            return SimpleNamespace(status_code=200 if data else 404, json=lambda: data)

        return SimpleNamespace(root="/repos/example/repository", request=Mock(side_effect=request))

    def test_fork_pull_request_comes_from_api_branch_match(self):
        pull = {
            "number": 5,
            "user": {"login": "author"},
            "head": {"ref": "feature", "repo": {"full_name": "Fork/Repository"}},
        }
        github = self.api({"/repos/example/repository/pulls/5": pull})
        run_data = {"head_repository": {"full_name": "fork/repository"}, "head_branch": "feature"}

        self.assertIs(trusted_pull_request(github, run_data, 5), pull)
        self.assertIsNone(trusted_pull_request(github, {**run_data, "head_branch": "other"}, 5))
        self.assertIsNone(
            trusted_pull_request(github, {**run_data, "head_repository": {"full_name": "attacker/repository"}}, 5)
        )
        self.assertIsNone(trusted_pull_request(github, run_data, 6))
        github.request.reset_mock()
        self.assertIsNone(trusted_pull_request(github, run_data, "5"))
        github.request.assert_not_called()

    def test_review_events_take_content_from_api(self):
        root = "/repos/example/repository"
        pull = {"number": 5, "head": {"ref": "feature", "repo": {"full_name": "fork/repository"}}}
        review = {"id": 7, "user": {"login": "maintainer"}, "state": "APPROVED", "body": "ok"}
        comment = {"id": 9, "user": {"login": "maintainer"}, "body": "real", "pull_request_url": f"https://api.github.com{root}/pulls/5"}
        github = self.api({
            f"{root}/pulls/5": pull,
            f"{root}/pulls/5/reviews/7": review,
            f"{root}/pulls/comments/9": comment,
        })
        actor = {"login": "maintainer", "avatar_url": "https://avatars.githubusercontent.com/u/1"}
        run_data = {
            "head_repository": {"full_name": "fork/repository"},
            "head_branch": "feature",
            "actor": actor,
            "created_at": "2026-09-12T00:00:00Z",
        }
        forged_user = {"login": "someone-else"}

        payload = {
            "action": "submitted",
            "pull_request": {"number": 5, "user": forged_user},
            "review": {"id": 7, "user": forged_user, "body": "fake"},
            "comment": {"user": forged_user, "body": "fake"},
        }
        self.assertTrue(verify_pull_request_event(github, {**run_data, "event": "pull_request_review"}, payload))
        self.assertEqual((pull, review, actor), (payload["pull_request"], payload["review"], payload["sender"]))
        self.assertNotIn("comment", payload)
        payload = {"action": "submitted", "pull_request": {"number": 5}, "review": {"id": 8}}
        self.assertFalse(verify_pull_request_event(github, {**run_data, "event": "pull_request_review"}, payload))

        review_comment = {**run_data, "event": "pull_request_review_comment"}
        payload = {"action": "created", "pull_request": {"number": 5}, "comment": {"id": 9, "body": "fake"}}
        self.assertTrue(verify_pull_request_event(github, review_comment, payload))
        self.assertIs(payload["comment"], comment)
        payload = {"action": "deleted", "pull_request": {"number": 5}, "comment": {"id": 9}}
        self.assertFalse(verify_pull_request_event(github, review_comment, payload))
        payload = {"action": "deleted", "pull_request": {"number": 5}, "comment": {"id": 10, "body": "fake", "user": forged_user}}
        self.assertTrue(verify_pull_request_event(github, review_comment, payload))
        self.assertEqual({"id": 10, "user": actor, "body": "", "in_reply_to_id": None}, payload["comment"])

        comment["pull_request_url"] = f"https://api.github.com{root}/pulls/6"
        payload = {"action": "edited", "pull_request": {"number": 5}, "comment": {"id": 9}}
        self.assertFalse(verify_pull_request_event(github, review_comment, payload))

    def test_pull_request_state_is_taken_at_event_time(self):
        root = "/repos/example/repository"
        pull = {
            "number": 5,
            "head": {"ref": "feature", "repo": {"full_name": "fork/repository"}},
            "state": "closed",
            "merged": True,
            "merged_at": "2026-09-12T02:00:00Z",
            "closed_at": "2026-09-12T02:00:00Z",
        }
        github = self.api({f"{root}/pulls/5": pull})
        run_data = {
            "event": "pull_request",
            "head_repository": {"full_name": "fork/repository"},
            "head_branch": "feature",
            "actor": {"login": "author"},
            "created_at": "2026-09-12T01:00:00Z",
        }
        payload = {
            "action": "opened",
            "repository": {"full_name": "example/repository"},
            "pull_request": {"number": 5},
            "comment": {"user": {"login": "maintainer"}, "body": "fake"},
            "review": {"user": {"login": "maintainer"}, "body": "fake"},
        }

        self.assertTrue(verify_pull_request_event(github, run_data, payload))
        self.assertEqual(("open", False), (payload["pull_request"]["state"], payload["pull_request"]["merged"]))
        self.assertEqual({"action", "repository", "pull_request", "sender"}, set(payload))

        pull.update(state="closed", merged=True)
        payload = {"action": "closed", "pull_request": {"number": 5}}
        self.assertTrue(verify_pull_request_event(github, {**run_data, "created_at": "2026-09-12T02:00:05Z"}, payload))
        self.assertEqual(("closed", True), (payload["pull_request"]["state"], payload["pull_request"]["merged"]))


def fork_run(identifier, created_at, conclusion="success", repository="fork/repository"):
    return {
        "id": identifier,
        "created_at": created_at,
        "status": "completed",
        "conclusion": conclusion,
        "run_attempt": 3,
        "event": "pull_request",
        "head_repository": {"full_name": repository},
        "actor": {"login": "author"},
    }


class CollectTests(unittest.TestCase):
    @staticmethod
    def collect(runs, payload):
        github = SimpleNamespace(
            root="/repos/example/repository",
            repository="example/repository",
            pages=Mock(return_value=iter(runs)),
            event_artifact=Mock(return_value=payload),
        )
        state = SimpleNamespace(
            github=github,
            data={"cursor": "2026-01-01T00:00:00Z", "seen": {}, "pending": {}, "messages": {}},
            save=Mock(),
        )
        errors = collect(state, CONFIG, Mock(), float("inf"))
        return state.data["cursor"], errors

    def test_broken_fork_artifact_does_not_block_collection(self):
        created_at = "2026-01-02T00:00:00Z"
        payloads = (
            [],
            {"sender": {"login": "attacker"}},
            {"sender": {"login": "author"}, "pull_request": None},
        )
        for payload in payloads:
            with self.subTest(payload=payload):
                cursor, errors = self.collect([fork_run(1, created_at)], payload)
                self.assertGreater(cursor, created_at)
                self.assertEqual(0, errors)

    def test_broken_artifact_from_repository_is_retried(self):
        created_at = "2026-01-02T00:00:00Z"
        cursor, errors = self.collect([fork_run(1, created_at, repository="example/repository")], [])

        self.assertEqual(created_at, cursor)
        self.assertEqual(1, errors)

    def test_unapproved_fork_run_waits_one_day(self):
        now = datetime.now(UTC)
        recent = (now - timedelta(hours=1)).strftime("%Y-%m-%dT%H:%M:%SZ")
        stale = (now - timedelta(hours=25)).strftime("%Y-%m-%dT%H:%M:%SZ")

        cursor, _ = self.collect([fork_run(1, recent, "action_required")], {})
        self.assertEqual(recent, cursor)
        cursor, _ = self.collect([fork_run(1, stale, "action_required")], {})
        self.assertGreater(cursor, stale)


class TransportTests(unittest.TestCase):
    @patch("discord_notifications.transport.requests.post")
    def test_new_message_timeout_is_not_retried_automatically(self, post):
        post.side_effect = requests.Timeout

        with self.assertRaises(DiscordDeliveryUncertainError):
            send_message(
                "https://discord.com/api/webhooks/1/token",
                {"content": "test"},
                attempts=6,
                retry_ambiguous_creates=False,
            )

        post.assert_called_once()


class WorkflowTests(unittest.TestCase):
    def test_capture_skips_bots_but_keeps_bot_merges(self):
        capture = (
            Path(__file__).resolve().parents[3]
            / ".github"
            / "workflows"
            / "sunrise-discord-events.yml"
        ).read_text(encoding="utf-8")

        self.assertIn("github.event.sender.type != 'Bot'", capture)
        self.assertIn("github.event.pull_request.merged == true", capture)

    def test_delivery_does_not_queue_for_skipped_capture(self):
        delivery = (
            Path(__file__).resolve().parents[3]
            / ".github"
            / "workflows"
            / "sunrise-discord-delivery.yml"
        ).read_text(encoding="utf-8")

        self.assertIn("github.event.workflow_run.conclusion == 'success'", delivery)
        self.assertNotIn("\nconcurrency:\n", delivery)
        self.assertIn("    concurrency:\n", delivery)


if __name__ == "__main__":
    unittest.main()
