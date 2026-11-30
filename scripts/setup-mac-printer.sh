#!/bin/sh
set -eu

root=$(CDPATH= cd -- "$(dirname "$0")/.." && pwd)
mkdir -p "$root/data/inbox"

echo "The PA Pack agent must already be listening on 127.0.0.1:8631."
echo "From the repository root, with the desk running:"
echo "  docker compose stop agent"
echo "  dotnet run --project src/Agent"

if ! nc -z 127.0.0.1 8631; then
  echo "Nothing is listening on port 8631. Start the agent, then run this script again."
  exit 1
fi

sudo lpadmin -p PA-Pack -E -v ipp://127.0.0.1:8631/ipp/print -m everywhere -D "PA Pack" -L "Ordering office"
echo "Queue PA-Pack is ready."
echo "Print a fax with: lp -d PA-Pack samples/rowe-lumbar.pdf"
