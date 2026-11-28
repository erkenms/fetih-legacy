rec {
  endpoint = "https://c5d0a890b5bb2397e192cef5873bdd90.r2.cloudflarestorage.com";
  bucket = "fetih";
  # Public bucket behind indir.fetihoyun.com: patches and Fetih.exe. Never put backups here.
  indirBucket = "fetih-indir";
  indirUrl = "https://indir.fetihoyun.com";

  # After sourcing r2.env (R2_ACCESS_KEY_ID, R2_SECRET_ACCESS_KEY)
  rcloneEnv = ''
    export R2_ENDPOINT="${endpoint}"
    export R2_BUCKET="${bucket}"
    export RCLONE_CONFIG_R2_TYPE=s3
    export RCLONE_CONFIG_R2_PROVIDER=Cloudflare
    export RCLONE_CONFIG_R2_ACCESS_KEY_ID="$R2_ACCESS_KEY_ID"
    export RCLONE_CONFIG_R2_SECRET_ACCESS_KEY="$R2_SECRET_ACCESS_KEY"
    export RCLONE_CONFIG_R2_ENDPOINT="$R2_ENDPOINT"
    export RCLONE_CONFIG_R2_REGION=auto
    export RCLONE_CONFIG_R2_NO_CHECK_BUCKET=true
  '';
}
