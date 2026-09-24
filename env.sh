# source this: . ./env.sh
export KEEB_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
export DOTNET_ROOT="$KEEB_ROOT/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"
export AndroidSdkDirectory="$KEEB_ROOT/.android-sdk"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
