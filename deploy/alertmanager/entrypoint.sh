#!/bin/sh
# Alertmanager does not expand environment variables in its config file
# (the --config.expand-env flag belongs to Prometheus, not Alertmanager).
# Render the mounted template with the container's environment first, then
# hand the rendered file to Alertmanager.
set -eu

CONFIG_SOURCE=/etc/alertmanager/alertmanager.yml
CONFIG_RENDERED=/tmp/alertmanager.yml

cp "$CONFIG_SOURCE" "$CONFIG_RENDERED"

for name in \
  ALERTMANAGER_SMTP_SMARTHOST \
  ALERTMANAGER_SMTP_FROM \
  ALERTMANAGER_SMTP_USER \
  ALERTMANAGER_SMTP_PASSWORD \
  ALERTMANAGER_SMTP_REQUIRE_TLS \
  ALERTMANAGER_EMAIL_TO
do
  token="\${$name}"
  value=$(printenv "$name" 2>/dev/null || true)

  # Literal replacement via index/substr: values containing &, \, | or $ must
  # not be interpreted as sed/gsub syntax.
  TOKEN="$token" VALUE="$value" awk '
    BEGIN {
      token = ENVIRON["TOKEN"]
      value = ENVIRON["VALUE"]
    }
    {
      line = $0
      out = ""
      while ((position = index(line, token)) > 0) {
        out = out substr(line, 1, position - 1) value
        line = substr(line, position + length(token))
      }
      print out line
    }
  ' "$CONFIG_RENDERED" > "$CONFIG_RENDERED.tmp"

  mv "$CONFIG_RENDERED.tmp" "$CONFIG_RENDERED"
done

exec /bin/alertmanager \
  --config.file="$CONFIG_RENDERED" \
  --storage.path=/alertmanager
