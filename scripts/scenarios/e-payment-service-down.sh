#!/usr/bin/env bash
# Scenario E: the Payment Service is down (503) on every attempt. 5 attempts with growing waits, then ManualReview.
#   scripts/scenarios/e-payment-service-down.sh
source "$(dirname "$0")/_scenario.sh"

title "E. Payment Service down: no endless retries"
mock_mode unavailable 5
ANNUITY="$(random_annuity)"
publish "$ANNUITY" "$(activation_json "$ANNUITY")"

steps \
  "activation consumer| saved to the inbox.| $BP_CONSUMER" \
  "instruction creator| instruction created as Pending.| $BP_CREATOR" \
  "instruction submitter| keep it running. Each POST -> 503 -> back to Pending with a growing wait (about 10 s, 20 s, 40 s, 80 s; watch NextAttemptAtUtc). After the 5th attempt -> ManualReview. About 2.5 minutes.| $BP_SUBMITTER (then PaymentInstruction.MarkSubmissionTransientFailure)" \
  "outbox publisher| one status event per change, ending with ManualReview.| $BP_PUBLISHER"
echo
echo "Then a person decides (needs the service running, any profile):"
echo "  scripts/review.sh P-xxxxx Resend \"Provider was down; confirmed nothing was received\""
