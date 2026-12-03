"""Verify only the probe's explicitly recorded disposable MIME fixtures."""
import email.policy
import hashlib
import json
from email.parser import BytesParser
from pathlib import Path
import sys

manifest = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8"))
with Path(manifest["eml"]).open("rb") as source:
    message = BytesParser(policy=email.policy.default).parse(source)
assert message["X-Unsent"] == "1"
assert message["To"] == ""
assert message.is_multipart()
attachments = list(message.iter_attachments())
assert len(attachments) == len(manifest["attachments"])
for part, expected in zip(attachments, manifest["attachments"]):
    expected = Path(expected)
    assert part.get_filename() == expected.name, (part.get_filename(), expected.name)
    decoded = part.get_payload(decode=True)
    assert len(decoded) == expected.stat().st_size
    assert hashlib.sha256(decoded).digest() == hashlib.sha256(expected.read_bytes()).digest()
    print(f"PASS {expected.name}: {len(decoded)} bytes, SHA-256 identical")
assert not message.defects, message.defects
print("PASS local multipart MIME, Korean filenames, blank recipient, no transmission")
